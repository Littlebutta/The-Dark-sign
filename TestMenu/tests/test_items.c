#include "items.h"
#include "bossfight.h"
#include "spawnlookup.h"
#include "singleton_scan.h"

#include <stdio.h>
#include <string.h>

static int failures;
#define CHECK(cond) do { if (!(cond)) { printf("FAIL %s:%d %s\n", __FILE__, __LINE__, #cond); failures++; } } while (0)

static void put32(unsigned char *at, int v) { memcpy(at, &v, 4); }

/* A fake image: one FD4DerivedSingleton registration (named "CSFeMan" by string) and one FD4Singleton registration
   (named through a getter), shaped as from-singleton's find.rs expects them. */
static void singleton_tests(void)
{
    static unsigned char image[0x1000];
    memset(image, 0xCC, sizeof image);
    unsigned char *t = image + 0x100;
    const unsigned char derived[] = {
        0x48, 0x8B, 0x05, 0, 0, 0, 0,       /* 0  mov rax, [rip+static] */
        0x48, 0x85, 0xC0,                   /* 7  test rax, rax */
        0x75, 0x20,                         /* 10 jnz */
        0x48, 0x8D, 0x0D, 0, 0, 0, 0,       /* 12 lea rcx */
        0xBA, 1, 0, 0, 0,                   /* 19 mov edx, 1 */
        0x4C, 0x8D, 0x05, 0, 0, 0, 0,       /* 24 lea r8 */
        0x4C, 0x8D, 0x0D, 0, 0, 0, 0,       /* 31 lea r9, [rip+name] */
        0xE8, 0, 0, 0, 0};                  /* 38 call */
    memcpy(t, derived, sizeof derived);
    put32(t + 3, 0x808 - (0x100 + 7));
    put32(t + 34, 0xA00 - (0x100 + 38));
    memcpy(image + 0xA00, "CSFeMan", 8);
    const unsigned char fd4[] = {
        0x48, 0x8B, 0x05, 0, 0, 0, 0,       /* 64 mov rax, [rip+static] */
        0x48, 0x85, 0xC0,                   /* 71 test */
        0x75, 0x20,                         /* 74 jnz */
        0x48, 0x8D, 0x0D, 0, 0, 0, 0,       /* 76 lea rcx, [rip+reflection] */
        0xE8, 0, 0, 0, 0,                   /* 83 call getter */
        0xBA, 2, 0, 0, 0,                   /* 88 mov edx, 2 */
        0x48, 0x8D, 0x0D, 0, 0, 0, 0,       /* 93 lea rcx */
        0x4C, 0x8D, 0x05, 0, 0, 0, 0,       /* 100 lea r8 */
        0x4C, 0x8B, 0xC8,                   /* 107 mov r9, rax */
        0xE8, 0, 0, 0, 0};                  /* 110 call */
    memcpy(t + 64, fd4, sizeof fd4);
    put32(t + 64 + 3, 0x810 - (0x100 + 64 + 7));
    put32(t + 76 + 3, 0xB00 - (0x100 + 83));
    put32(t + 83 + 1, 0x150 - (0x100 + 88));
    DksSingletonHit hits[8];
    int n = dks_singleton_scan(image, 0x100, 0x200, 0x800, 0x880, hits, 8);
    CHECK(n == 2);
    CHECK(n >= 1 && hits[0].derived && hits[0].static_rva == 0x808 && hits[0].name_rva == 0xA00);
    CHECK(n >= 2 && !hits[1].derived && hits[1].static_rva == 0x810 && hits[1].name_rva == 0xB00 && hits[1].getter_rva == 0x150);
    /* A static outside .data is no singleton. */
    CHECK(dks_singleton_scan(image, 0x100, 0x200, 0x900, 0x980, hits, 8) == 0);
}

/* The game's sets of characters, as spawnlookup.h describes them. */
typedef struct {
    const DksChrSetCalls *calls;
    int32_t places;
    uintptr_t chr[3];
    int asked;
} FakeSet;

static int32_t fake_count(DksChrSet *set) { return ((FakeSet *)set)->places; }
static uintptr_t fake_at(DksChrSet *set, int32_t place)
{
    ((FakeSet *)set)->asked++;
    return ((FakeSet *)set)->chr[place];
}

static uintptr_t fake_chr(uint32_t entity)
{
    static uint32_t room[4][0x200 / 4];
    static int n;
    room[n][DKS_CHR_ENTITY_ID / 4] = entity;
    return (uintptr_t)room[n++];
}

static void lookup_tests(void)
{
    static const DksChrSetCalls calls = {fake_count, fake_at};
    uintptr_t boss = fake_chr(1039298900u), clone = fake_chr(1039298901u), other = fake_chr(37000850u);
    FakeSet players = {&calls, 1, {other}, 0}, spawned = {&calls, 3, {0, boss, clone}, 0};
    DksChrSetEntry sets[] = {{(DksChrSet *)&players, {0, 0}}, {NULL, {0, 0}}, {(DksChrSet *)&spawned, {0, 0}}};
    CHECK(sizeof sets[0] == 0x18);
    DksChrSet *last = NULL;
    CHECK(dks_sets_find(sets, 3, 1039298905u, &last) == 0 && last == NULL);
    CHECK(dks_sets_find(sets, 3, 1039298901u, &last) == clone && last == (DksChrSet *)&spawned);
    players.asked = 0;
    CHECK(dks_sets_find(sets, 3, 1039298900u, &last) == boss && players.asked == 0); /* only the menu's set is asked again */
    CHECK(dks_sets_find(sets, 3, 1039298902u, &last) == 0);
    /* After a loading screen the menu's set can stand elsewhere: the one kept from before is no longer among the sets. */
    DksChrSetEntry reloaded[] = {{(DksChrSet *)&players, {0, 0}}, {(DksChrSet *)&spawned, {0, 0}}};
    last = (DksChrSet *)&reloaded;
    CHECK(dks_sets_find(reloaded, 2, 1039298900u, &last) == boss && last == (DksChrSet *)&spawned);
}

static void fight_tests(void)
{
    DksFight f;
    /* The porter's own selftest line (MapPortChecks.Kits.cs SpawnSteps). */
    CHECK(dks_parse_fight_line("c7140\t71400000\tBoss 14000850\tc7140:71400000:71400000:0:0:0:0,c7140:71400001:71400000:0:1:4:1\t"
                               "start>b:0:0:1000905140;start>m:m000371000.wav;hp:0:0.5>m:m000371001.wav,b:1:1:1000905141,c:1\r\n", &f));
    CHECK(f.chr == 7140 && f.npc_param == 71400000 && strcmp(f.name, "Boss 14000850") == 0);
    CHECK(f.chars_len == 2 && !f.chars[0].late && f.chars[1].late && f.chars[1].npc_param == 71400001 && f.chars[1].offset[2] == 4.0f);
    CHECK(f.steps_len == 3 && f.steps[0].when == DKS_WHEN_START && f.steps[0].actions[0].kind == 'b' && f.steps[0].actions[0].name == 1000905140);
    CHECK(f.steps[1].actions[0].kind == 'm' && strcmp(f.steps[1].actions[0].file, "m000371000.wav") == 0);
    CHECK(f.steps[2].when == DKS_WHEN_HP && f.steps[2].who == 0 && f.steps[2].ratio == 0.5f && f.steps[2].actions_len == 3);
    CHECK(f.steps[2].actions[1].who == 1 && f.steps[2].actions[1].slot == 1 && f.steps[2].actions[2].kind == 'c' && f.steps[2].actions[2].who == 1);
    /* A condition or action on a character the line doesn't list is dropped, the rest kept; no steps is fine. */
    CHECK(dks_parse_fight_line("c5000\t5\tX\tc5000:5:5:0:0:0:0\thp:3:0.5>m:a.wav;fx:0:700010636>c:4,m:b.wav", &f));
    CHECK(f.steps_len == 1 && f.steps[0].when == DKS_WHEN_FX && f.steps[0].effect == 700010636 && f.steps[0].actions_len == 1);
    CHECK(dks_parse_fight_line("c5000\t5\tX\tc5000:5:5:0:0:0:0", &f) && f.steps_len == 0);
    CHECK(!dks_parse_fight_line("# boss model\tNpcParam", &f));
    CHECK(!dks_parse_fight_line("c5000\t5\tX\tbad", &f));
    /* A fight led by a person (BossSpawns.cs Look): c0000 with its look, a second person brought in at 65% HP. */
    CHECK(dks_parse_fight_line("c0000\t1500021800\tHalflight\tc0000:1500021800:1500021800:0:0:0:0:3021800,"
                               "c0000:1500021710:1600021700:0.301:0:9.278:1:3021700\tstart>b:0:0:1000906022;hp:0:0.65>c:1\r\n", &f));
    CHECK(f.chr == 0 && f.npc_param == 1500021800 && f.chars_len == 2 && f.chars[0].chara_init == 3021800);
    CHECK(f.chars[1].chr == 0 && f.chars[1].late && f.chars[1].chara_init == 3021700 && f.steps_len == 2);
    DksSpawnable s;
    CHECK(dks_fight_as_spawnable(&f, &s) && s.chr == 0 && s.boss && s.npc_param == 1500021800 && s.think_param == 1500021800);
    CHECK(s.chara_init == 3021800 && s.body == DKS_BODY_DS3 && strcmp(s.game, "DS3") == 0 && strcmp(s.name, "Halflight") == 0);
    /* A person partner: the Greatwolf's fight brings the Champion's Gravetender, whose health brings the wolf's bar. */
    CHECK(dks_parse_fight_line("c7135\t71350001\tGravetender's Greatwolf\tc7135:71350001:71359000:0:0:0:1,"
                               "c0000:1500021300:1500021300:-0.929:0:-12:0:3021300\thp:1:0.45>c:0,b:0:1:1000906030", &f));
    CHECK(f.chars_len == 2 && f.chars[0].chara_init == 0 && f.chars[1].chr == 0 && f.chars[1].chara_init == 3021300 && f.steps_len == 1);
    CHECK(!dks_fight_as_spawnable(&f, &s)); /* the wolf is in the spawn list already */
    /* No look, no person: a person partner without one ends the list there (its steps go), and a fight led by one is
       not valid; a seven-field character still parses. */
    CHECK(dks_parse_fight_line("c7135\t71350001\tW\tc7135:71350001:71359000:0:0:0:1,c0000:5:5:0:0:0:0\thp:1:0.45>c:0", &f));
    CHECK(f.chars_len == 1 && f.steps_len == 0);
    CHECK(!dks_parse_fight_line("c0000\t5\tX\tc0000:5:5:0:0:0:0", &f));
    CHECK(!dks_parse_fight_line("c0000\t5\tX\tc7135:5:5:0:0:0:0:7", &f)); /* the model column names the boss */
    /* The fight's own scripts (SpawnKits.cs Column): the first stage, then partners, with their place in the fight's own
       list. Gael's scripts begin with the stage that isn't in that list. */
    CHECK(dks_parse_fight_line("c7200\t720\tGael\tc7200:720:720:0:0:0:1\tstart>b:0:0:1\t4:1039292937:20:1039292939:20:1039292681:60:"
                               "1039298900:10|c7201:721:721:0:0:0:0:0:-1,c7200:720:720:1.807:0:-11.863:0:0:0\r\n", &f));
    CHECK(f.scripts.rounds == 4 && f.scripts.start == 1039292937u && f.scripts.start_step == 20 && f.scripts.taken == 1039292939u &&
          f.scripts.taken_step == 20 && f.scripts.done == 1039292681u && f.scripts.done_step == 60 && f.scripts.entity == 1039298900u &&
          f.scripts.entity_step == 10 && f.scripts.chars_len == 2);
    CHECK(f.scripts.chars[0].chr == 7201 && f.scripts.as[0] == -1 && f.scripts.chars[1].npc_param == 720 && f.scripts.as[1] == 0 &&
          f.scripts.chars[1].offset[2] == -11.863f && f.steps_len == 1);
    /* None, or one character short: the fight stays, without scripts. */
    CHECK(dks_parse_fight_line("c5000\t5\tX\tc5000:5:5:0:0:0:0\tstart>b:0:0:1", &f) && f.scripts.rounds == 0);
    CHECK(dks_parse_fight_line("c5000\t5\tX\tc5000:5:5:0:0:0:0\t\t4:1:20:2:20:3:60:4:10|c5000:5:5:0:0:0:0:0:0,bad", &f) &&
          f.scripts.rounds == 0 && f.chars_len == 1);
    CHECK(dks_parse_fight_line("c5000\t5\tX\tc5000:5:5:0:0:0:0\t\t4:1:20:2:20:3:60:4:10|c5000:5:5:0:0:0:0:0:1", &f) && f.scripts.rounds == 0);
    CHECK(dks_parse_fight_line("c5000\t5\tX\tc5000:5:5:0:0:0:1:0", &f) && f.chars[0].late && f.chars[0].chara_init == 0);
    /* Placing: 4 m ahead and 2 m right of a boss facing +X (right is then -Z). */
    float boss[3] = {10, 5, 20}, off[3] = {2, 1, 4}, out[3];
    dks_fight_place(boss, 1, 0, off, out);
    CHECK(out[0] > 13.99f && out[0] < 14.01f && out[1] > 5.99f && out[1] < 6.01f && out[2] > 17.99f && out[2] < 18.01f);
}

int main(void)
{
    DksItem item;
    CHECK(dks_parse_item_line("4C4B400\tWeapon\t25\t1\tAstora Straight Sword\r\n", &item));
    CHECK(item.id == 80000000u && strcmp(item.kind, "Weapon") == 0 && item.max_upgrade == 25 && item.infusable);
    CHECK(strcmp(item.name, "Astora Straight Sword") == 0 && strcmp(item.game, "ER") == 0);
    CHECK(dks_parse_item_line("4C4B400\tWeapon\t25\t1\tAstora Straight Sword\tDS3\n", &item));
    CHECK(strcmp(item.name, "Astora Straight Sword") == 0 && strcmp(item.game, "DS3") == 0);
    CHECK(dks_item_give_id(&item, 1, 10) == 80000110u);  /* Heavy +10 */
    CHECK(dks_item_give_id(&item, 13, 99) == 80000025u); /* bad affinity -> Standard, upgrade clamped */

    CHECK(dks_parse_item_line("1000000\tWeapon\t10\t0\tSomber Blade", &item));
    CHECK(dks_item_give_id(&item, 4, 12) == 0x100000Au);  /* not infusable, +10 max */

    CHECK(dks_parse_item_line("400000AF\tItem\t0\t0\tGolden Rune [1]", &item));
    CHECK(item.id == 0x400000AFu && dks_item_give_id(&item, 3, 5) == 0x400000AFu);

    CHECK(!dks_parse_item_line("zz\tItem\t0\t0\tBad", &item));
    CHECK(!dks_parse_item_line("40000001\tItem\t0", &item));
    CHECK(!dks_parse_item_line("40000001\tItem\t0\t0\t", &item));

    DksPattern p;
    CHECK(dks_parse_pattern("48 8B 05 ? ? ?? ? 48 85", &p) && p.len == 9 && p.mask[3] == 0 && p.bytes[8] == 0x85);
    CHECK(!dks_parse_pattern("48 8G", &p));
    const unsigned char data[] = {0x00, 0x48, 0x8B, 0x05, 1, 2, 3, 4, 0x48, 0x85, 0xC0};
    CHECK(dks_parse_pattern("48 8B 05 ? ? ? ? 48 85", &p) && dks_find_pattern(data, sizeof data, &p) == 1);
    CHECK(dks_parse_pattern("48 8B 06", &p) && dks_find_pattern(data, sizeof data, &p) == -1);

    CHECK(dks_name_matches("Astora Straight Sword", "straight"));
    CHECK(dks_name_matches("Longsword", ""));
    CHECK(!dks_name_matches("Longsword", "katana"));

    int vagabond[DKS_ATTRIBUTES] = {15, 10, 11, 14, 13, 9, 9, 7};
    CHECK(dks_level_for(vagabond) == 9);
    int maxed[DKS_ATTRIBUTES] = {99, 99, 99, 99, 99, 99, 99, 99};
    CHECK(dks_level_for(maxed) == 713);
    int wild[DKS_ATTRIBUTES] = {0, 150, 5, 5, 5, 5, 5, 5};
    CHECK(dks_level_for(wild) == 1 + 99 + 30 - 79);

    DksSpawnable sp;
    CHECK(dks_parse_spawn_line("DS3\tc7000\t70000000\t43000000\t0\tLothric Knight\r\n", &sp));
    CHECK(strcmp(sp.game, "DS3") == 0 && sp.chr == 7000 && sp.npc_param == 70000000 && sp.think_param == 43000000);
    CHECK(!sp.boss && strcmp(sp.name, "Lothric Knight") == 0);
    CHECK(sp.body == DKS_BODY_UNKNOWN && dks_spawn_has_own_model(&sp)); /* old list: the ID range decides */
    CHECK(dks_parse_spawn_line("ER\tc2275\t22750020\t22750000\t1\tGiant Crab", &sp) && sp.boss && sp.chr == 2275);
    CHECK(dks_spawn_has_own_model(&sp));
    /* The body column: Elden Ring ships c7000 itself, so a DS3 entry left on it is an Elden Ring body. */
    CHECK(dks_parse_spawn_line("DS3\tc7000\t71260000\t70001000\t0\tTree Woman - Ariandel\ter\r\n", &sp));
    CHECK(sp.body == DKS_BODY_ER && !dks_spawn_has_own_model(&sp) && strcmp(sp.name, "Tree Woman - Ariandel") == 0);
    CHECK(dks_parse_spawn_line("DS3\tc7031\t70310000\t43000000\t0\tBoreal Outrider Knight\tds3\n", &sp));
    CHECK(sp.body == DKS_BODY_DS3 && dks_spawn_has_own_model(&sp));
    CHECK(dks_parse_spawn_line("DS3\tc3061\t70310000\t43000000\t0\tBoreal Outrider Knight\ter", &sp) && !dks_spawn_has_own_model(&sp));
    CHECK(dks_parse_spawn_line("ER\tc7000\t70001065\t70001000\t0\tFallen Hawks Soldier\ter", &sp) && dks_spawn_has_own_model(&sp));
    /* The from column: the Pus of Man is spawned as its hollow first (Porter SpawnList.Transforms). */
    CHECK(dks_parse_spawn_line("DS3\tc7005\t70050000\t70059000\t0\tPus of Man\tds3\tfrom c7006:70060011:70069054\r\n", &sp));
    CHECK(sp.body == DKS_BODY_DS3 && sp.from_chr == 7006 && sp.from_npc == 70060011 && sp.from_think == 70069054);
    CHECK(sp.chr == 7005 && sp.npc_param == 70050000 && strcmp(sp.name, "Pus of Man") == 0);
    CHECK(dks_parse_spawn_line("DS3\tc7031\t70310000\t43000000\t0\tBoreal Outrider Knight\tds3\n", &sp) && sp.from_chr == 0);
    CHECK(dks_parse_spawn_line("DS3\tc7005\t70050000\t70059000\t0\tPus of Man\tds3\tfrom nonsense", &sp) && sp.from_chr == 0);
    CHECK(!dks_parse_spawn_line("# game\tmodel\tNpcParam\tThinkParam\tboss\tname", &sp));
    CHECK(!dks_parse_spawn_line("BB\tc2275\t22750020\t22750000\t0\tX", &sp));
    CHECK(!dks_parse_spawn_line("ER\tx2275\t22750020\t22750000\t0\tX", &sp));
    CHECK(!dks_parse_spawn_line("ER\tc2275\tabc\t22750000\t0\tX", &sp));
    CHECK(!dks_parse_spawn_line("ER\tc2275\t22750020", &sp));

    float player[3] = {10, 5, 20}, out[3];
    float facing_z[4] = {0, 0, 0, 1};             /* no rotation: facing +Z */
    dks_spawn_position(player, facing_z, 2, out);  /* middle of the first row */
    CHECK(out[0] > 9.99f && out[0] < 10.01f && out[1] > 5.2f && out[2] > 22.99f && out[2] < 23.01f);
    float facing_x[4] = {0, 0.70710678f, 0, 0.70710678f}; /* 90 degrees about Y: +Z turns to +X */
    dks_spawn_position(player, facing_x, 2, out);
    CHECK(out[0] > 12.99f && out[0] < 13.01f && out[2] > 19.99f && out[2] < 20.01f);
    float broken[4] = {0, 0, 0, 0};
    dks_spawn_position(player, broken, 7, out);    /* second row, no facing: still somewhere near */
    CHECK(out[2] > 24.4f && out[2] < 24.6f);

    /* Fly: 20 m/s for half a second along the facing, or straight up/down. */
    dks_fly_step(player, facing_x, 1, 0, 20.0f, 0.5f, out);
    CHECK(out[0] > 19.99f && out[0] < 20.01f && out[1] > 4.99f && out[1] < 5.01f && out[2] > 19.99f && out[2] < 20.01f);
    dks_fly_step(player, facing_z, 0, -1, 20.0f, 0.5f, out);
    CHECK(out[0] > 9.99f && out[0] < 10.01f && out[1] > -5.01f && out[1] < -4.99f && out[2] > 19.99f && out[2] < 20.01f);
    dks_fly_step(player, broken, 1, 1, 20.0f, -1.0f, out); /* a bad frame time doesn't move anything */
    CHECK(out[0] == player[0] && out[1] == player[1] && out[2] == player[2]);

    singleton_tests();
    fight_tests();
    lookup_tests();

    if (failures)
        return 1;
    printf("test_items: all passed\n");
    return 0;
}
