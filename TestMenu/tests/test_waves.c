/* Wave survival's pure parts (src/waves_logic.c). */
#include "waves.h"

#include <math.h>
#include <stdio.h>
#include <string.h>

static int failures;
#define CHECK(cond, what)                                                                                              \
    do {                                                                                                               \
        if (!(cond)) {                                                                                                 \
            printf("FAIL %s (%s:%d)\n", what, __FILE__, __LINE__);                                                     \
            failures++;                                                                                                \
        }                                                                                                              \
    } while (0)

static DksSpawnable spawnable(const char *game, int chr, const char *name, int body)
{
    DksSpawnable s;
    memset(&s, 0, sizeof s);
    snprintf(s.game, sizeof s.game, "%s", game);
    s.chr = chr;
    snprintf(s.name, sizeof s.name, "%s", name);
    s.body = body;
    return s;
}

int main(void)
{
    CHECK(dks_wave_pool_parse("DS3") == DKS_POOL_DS3 && dks_wave_pool_parse("er") == DKS_POOL_ER &&
              dks_wave_pool_parse("both") == DKS_POOL_BOTH && dks_wave_pool_parse("") == DKS_POOL_BOTH && dks_wave_pool_parse(NULL) == DKS_POOL_BOTH,
          "pool names");

    DksSpawnable hollow = spawnable("DS3", 7010, "Hollow Soldier", DKS_BODY_DS3);
    DksSpawnable onEr = spawnable("DS3", 4350, "Lothric Knight", DKS_BODY_ER);
    DksSpawnable keeper = spawnable("DS3", 7041, "Fire Keeper - Firelink Shrine", DKS_BODY_DS3);
    DksSpawnable crab = spawnable("ER", 2275, "Giant Crab", DKS_BODY_ER);
    CHECK(dks_wave_spawnable(&hollow, DKS_POOL_BOTH) && dks_wave_spawnable(&hollow, DKS_POOL_DS3) && !dks_wave_spawnable(&hollow, DKS_POOL_ER), "DS3 enemy by pool");
    CHECK(!dks_wave_spawnable(&onEr, DKS_POOL_BOTH), "a DS3 enemy on an Elden Ring body is left out");
    CHECK(!dks_wave_spawnable(&keeper, DKS_POOL_BOTH), "the Fire Keeper is no enemy");
    DksSpawnable stage = spawnable("DS3", 7999, "TEST 1 Jailer: Elden Ring template files only", DKS_BODY_DS3);
    DksSpawnable greatest = spawnable("DS3", 7010, "Greatest Test Hollow", DKS_BODY_DS3);
    CHECK(!dks_wave_spawnable(&stage, DKS_POOL_BOTH) && !dks_wave_spawnable(&stage, DKS_POOL_DS3), "the porter's staged enemy tests never join a wave");
    CHECK(dks_wave_spawnable(&greatest, DKS_POOL_DS3), "only the TEST label is left out, not names that hold \"test\"");
    CHECK(dks_wave_spawnable(&crab, DKS_POOL_ER) && !dks_wave_spawnable(&crab, DKS_POOL_DS3), "ER enemy by pool");

    DksItem sword = {0x003D0900, "Weapon", 25, 1, "Longsword", "ER"};
    DksItem somber = {0x00C80000, "Weapon", 10, 0, "Moonveil", "ER"};
    DksItem arrow = {0x02FAF080, "Weapon", 0, 0, "Arrow", "ER"};
    DksItem ring = {0x20000064, "Talisman", 0, 0, "Ring", "DS3"};
    CHECK(dks_wave_sellable(&sword, DKS_POOL_BOTH) && !dks_wave_sellable(&sword, DKS_POOL_DS3), "weapons by pool");
    CHECK(!dks_wave_sellable(&arrow, DKS_POOL_BOTH) && !dks_wave_sellable(&ring, DKS_POOL_BOTH), "no ammunition or talismans");

    int normals, bosses;
    dks_wave_size(1, 5, &normals, &bosses);
    CHECK(normals == 1 && bosses == 0, "wave 1: one enemy (a gentle start)");
    dks_wave_size(2, 5, &normals, &bosses);
    CHECK(normals == 2, "wave 2: two");
    int last = 0, grows = 1;
    for (int w = 1; w <= 30; w++) {
        dks_wave_size(w, 5, &normals, &bosses);
        if (w % 5 && normals < last)
            grows = 0;
        if (w % 5)
            last = normals;
        CHECK(normals <= 40, "at most 40");
        if (w > 1 && w <= 15 && w % 5 && (w - 1) % 5) {
            int before, b2;
            dks_wave_size(w - 1, 5, &before, &b2);
            CHECK(normals - before <= 3, "early waves add a few at most");
        }
        CHECK((w % 5 == 0) == (bosses > 0), "bosses on every fifth wave only");
    }
    CHECK(grows, "ordinary waves never shrink");
    dks_wave_size(5, 5, &normals, &bosses);
    CHECK(bosses == 1, "first boss wave: one boss");
    dks_wave_size(15, 5, &normals, &bosses);
    CHECK(bosses == 2, "third boss wave: two");
    dks_wave_size(30, 5, &normals, &bosses);
    CHECK(bosses == 3, "sixth boss wave: three");
    dks_wave_size(4, 0, &normals, &bosses);
    CHECK(bosses == 0, "boss_every 0: no bosses");
    CHECK(dks_wave_cap(1) == 6 && dks_wave_cap(100) == 12, "arena cap");

    CHECK(dks_level_cost(1) == 673, "level 1 -> 2 costs 673 runes (Elden Ring)");
    CHECK(dks_level_cost(10) > dks_level_cost(1), "cost grows");
    long long prev = 0;
    int rising = 1;
    for (int l = 1; l < 713; l++) {
        long long c = dks_level_cost(l);
        if (c <= prev)
            rising = 0;
        prev = c;
    }
    CHECK(rising, "each level costs more than the last");
    CHECK(dks_level_cost(12) == (long long)floor(0.12 * 93.0 * 93.0) + 1, "past level 11 the curve steepens");

    CHECK(dks_weapon_price(&sword, 0) == 1200 && dks_weapon_price(&somber, 0) == 2000 && dks_weapon_price(&sword, 10) == 1200 + 960, "weapon prices");
    CHECK(dks_upgrade_price(0, 25) == 250 && dks_upgrade_price(24, 25) == 6250 && dks_upgrade_price(25, 25) == -1, "regular upgrades");
    CHECK(dks_upgrade_price(0, 10) == 900 && dks_upgrade_price(10, 10) == -1, "somber upgrades");
    CHECK(dks_wave_reward(1, 0) == 325 && dks_wave_reward(5, 1) == 3 * (1500 + 625), "rewards");

    DksArena a;
    CHECK(dks_parse_arena_line("m45_00_00_00\tm19_70_00_00\tPainted World\tSister Friede\t1039292400\t14500800\t1039292450\t1039290450\t31.5\r\n", &a) &&
              !strcmp(a.boss, "Sister Friede") && !strcmp(a.map, "Painted World") && a.warp_flag == 1039292400 &&
              a.wave_flag == 1039292450 && a.pending_flag == 1039290450 && fabsf(a.radius - 31.5f) < 0.01f,
          "arena line with its wave columns");
    CHECK(dks_parse_arena_line("m30_00_00_00\tm10_10_00_00\tHigh Wall\tVordt\t1039292401\t13000800", &a) && a.wave_flag == 0, "old line: no wave warp");
    CHECK(dks_parse_arena_line("x\ty\tz\tw\t1\t5\t0\t0\t0", &a) && a.wave_flag == 0, "zeros: no wave warp");
    CHECK(!dks_parse_arena_line("# header", &a), "header skipped");
    CHECK(dks_parse_arena_line("m45_00_00_00\tm19_70_00_00\tPainted World\tSister Friede\t1039292400\t14500800\t1039292450\t1039290450\t31.5"
                               "\t1039294002\t1039294100\t8\t1039294110\t1039294112\t1.5 -2 3.25\r\n", &a) &&
              a.coop_flag == 1039294002 && a.value_flag == 1039294100 && a.value_bits == 8 && a.fighting_flag == 1039294110 &&
              a.ready_flag == 1039294112 && fabsf(a.ready[0] - 1.5f) < 0.01f && fabsf(a.ready[1] + 2) < 0.01f && fabsf(a.ready[2] - 3.25f) < 0.01f,
          "co-op columns");
    CHECK(dks_parse_arena_line("m45_00_00_00\tm19_70_00_00\tPW\tFriede\t1\t2\t3\t4\t30\t0\t0\t0\t0\t0\t0 0 0", &a) && a.wave_flag == 3 && a.coop_flag == 0,
          "zeros: solo waves");
    CHECK(dks_parse_arena_line("m45_00_00_00\tm19_70_00_00\tPW\tFriede\t1\t2\t3\t4\t30", &a) && a.coop_flag == 0, "no co-op columns: solo waves");
    {
        int one_lsb[8] = {1, 0, 0, 0, 0, 0, 0, 0}, one_msb[8] = {0, 0, 0, 0, 0, 0, 0, 1}, two[8] = {1, 1, 0, 0, 0, 0, 0, 0};
        CHECK(dks_event_value_order(one_msb, 8) == 1 && dks_event_value_order(one_lsb, 8) == 0 && dks_event_value_order(two, 8) == -1,
              "bit order learned from the value 1");
        CHECK(dks_event_value(one_msb, 8, 1) == 1 && dks_event_value(one_lsb, 8, 0) == 1 && dks_event_value(two, 8, 0) == 3 &&
                  dks_event_value(two, 8, 1) == 192,
              "event values both ways");
    }
    CHECK(dks_wave_difficulty_parse("Hard") == DKS_DIFF_HARD && dks_wave_difficulty_parse("nightmare") == DKS_DIFF_NIGHTMARE &&
              dks_wave_difficulty_parse("easy") == DKS_DIFF_EASY && dks_wave_difficulty_parse("") == DKS_DIFF_NORMAL && dks_wave_difficulty_parse(NULL) == DKS_DIFF_NORMAL,
          "difficulty names");
    CHECK(dks_wave_difficulty_flag(DKS_DIFF_NORMAL) == 0 && dks_wave_difficulty_flag(DKS_DIFF_EASY) == 1039294120u &&
              dks_wave_difficulty_flag(DKS_DIFF_HARD) == 1039294121u && dks_wave_difficulty_flag(DKS_DIFF_NIGHTMARE) == 1039294122u,
          "difficulty flags as the porter numbers them (WaveRosters.EasyFlag...)");
    CHECK(dks_wave_strength_for_level(0) == 0 && dks_wave_strength_for_level(21) == 0 && dks_wave_strength_for_level(22) == 1 && dks_wave_strength_for_level(60) == 3 &&
              dks_wave_strength_for_level(129) == 6 && dks_wave_strength_for_level(130) == 7 && dks_wave_strength_for_level(713) == (1 << DKS_WAVE_STRENGTH_BITS) - 1 &&
              DKS_WAVE_STRENGTH_FLAG == DKS_WAVE_NIGHTMARE_FLAG + 1,
          "a run's strength by the character's level, flags as the porter numbers them (WaveStrength.Flag)");
    CHECK(dks_wave_difficulty_from_flags(0, 0, 0) == DKS_DIFF_NORMAL && dks_wave_difficulty_from_flags(1, 0, 0) == DKS_DIFF_EASY &&
              dks_wave_difficulty_from_flags(1, 1, 0) == DKS_DIFF_HARD && dks_wave_difficulty_from_flags(-1, -1, 1) == DKS_DIFF_NIGHTMARE,
          "difficulty from the flags");
    {
        int ne, be, nn, bn, nh, bh, nx, bx;
        dks_wave_size_at(3, 5, DKS_DIFF_EASY, &ne, &be);
        dks_wave_size_at(3, 5, DKS_DIFF_NORMAL, &nn, &bn);
        dks_wave_size_at(3, 5, DKS_DIFF_HARD, &nh, &bh);
        dks_wave_size_at(3, 5, DKS_DIFF_NIGHTMARE, &nx, &bx);
        CHECK(ne < nn && nh > nn && bn == 0 && bh == 0 && bx == 1, "solo: harder means more enemies; Nightmare's boss on wave 3");
        dks_wave_size_at(4, 5, DKS_DIFF_HARD, &nh, &bh);
        dks_wave_size_at(4, 5, DKS_DIFF_NORMAL, &nn, &bn);
        CHECK(bh == 1 && bn == 0, "Hard's boss on wave 4");
        CHECK(dks_wave_boss_every_at(0, DKS_DIFF_NIGHTMARE) == 0 && dks_wave_boss_every_at(2, DKS_DIFF_HARD) == 2, "no boss waves stays none; a shorter interval stays");
        CHECK(dks_wave_reward_at(2, 0, DKS_DIFF_EASY) < dks_wave_reward(2, 0) && dks_wave_reward_at(2, 0, DKS_DIFF_NIGHTMARE) == dks_wave_reward(2, 0) * 9 / 4,
              "runes scale with difficulty");
    }
    CHECK(dks_vendor_pool(DKS_VENDOR_FIRE_KEEPER, DKS_POOL_BOTH, 1) == DKS_POOL_DS3 && dks_vendor_pool(DKS_VENDOR_MELINA, DKS_POOL_BOTH, 1) == DKS_POOL_ER,
          "the Fire Keeper sells DS3 weapons, Melina Elden Ring ones");
    CHECK(dks_vendor_pool(DKS_VENDOR_FIRE_KEEPER, DKS_POOL_BOTH, 0) == DKS_POOL_BOTH && dks_vendor_pool(DKS_VENDOR_MELINA, DKS_POOL_BOTH, 0) == 0,
          "no Melina: the Fire Keeper sells both");
    CHECK(dks_vendor_pool(DKS_VENDOR_MELINA, DKS_POOL_DS3, 1) == 0 && dks_vendor_pool(DKS_VENDOR_FIRE_KEEPER, DKS_POOL_ER, 1) == 0 &&
              dks_vendor_pool(DKS_VENDOR_FIRE_KEEPER, DKS_POOL_ER, 0) == DKS_POOL_ER,
          "a one-game run: only that game's vendor (the Fire Keeper stands in for a missing Melina)");

    DksArena list[4];
    memset(list, 0, sizeof list);
    strcpy(list[0].boss, "Vordt"), strcpy(list[0].map, "High Wall"), list[0].wave_flag = 1, list[0].radius = 12;
    strcpy(list[1].boss, "Sister Friede"), strcpy(list[1].map, "Painted World"), list[1].wave_flag = 2, list[1].radius = 30;
    strcpy(list[2].boss, "Midir"), strcpy(list[2].map, "Ringed City"), list[2].wave_flag = 0, list[2].radius = 60;
    strcpy(list[3].boss, "Yhorm"), strcpy(list[3].map, "Profaned Capital"), list[3].wave_flag = 3, list[3].radius = 40;
    uint32_t rng = 1234;
    CHECK(dks_pick_arena(list, 4, "friede", &rng, DKS_ARENAS_ER) == 1 && dks_pick_arena(list, 4, "high wall", &rng, DKS_ARENAS_ANY) == 0, "an arena by name");
    CHECK(dks_pick_arena(list, 4, "midir", &rng, DKS_ARENAS_ANY) != 2, "never one without a wave warp");
    int seen1 = 0, seen3 = 0, other = 0;
    for (int i = 0; i < 200; i++) {
        int k = dks_pick_arena(list, 4, "", &rng, DKS_ARENAS_ER);
        seen1 += k == 1, seen3 += k == 3, other += k != 1 && k != 3;
    }
    CHECK(seen1 && seen3 && !other, "random: only large arenas with a wave warp");
    list[1].radius = list[3].radius = 10;
    CHECK(dks_pick_arena(list, 4, NULL, &rng, DKS_ARENAS_ANY) == 0, "no large one: the largest");
    list[0].wave_flag = list[1].wave_flag = list[3].wave_flag = 0;
    CHECK(dks_pick_arena(list, 4, NULL, &rng, DKS_ARENAS_ANY) == -1, "none with a wave warp");

    /* A co-op run moving on: the other arena whose run flag is on. */
    {
        DksArena three[3];
        memset(three, 0, sizeof three);
        three[0].coop_flag = 10, three[1].coop_flag = 11, three[2].coop_flag = 0;
        int on[3] = {0, 1, 1};
        CHECK(dks_moved_arena(three, on, 3, 0) == 1, "the arena whose run flag came on");
        int none[3] = {0, -1, 1};
        CHECK(dks_moved_arena(three, none, 3, 0) == -1, "no co-op arena on (unread, or no roster): the run ended");
        CHECK(DKS_WAVE_CONTINUE_FLAG == 1039294113u, "the continue flag as the porter numbers it (WaveRosters.ContinueRun)");
    }

    /* Elden Ring boss rooms (Porter ErBossArenas.WaveListLines). */
    {
        DksArena er;
        CHECK(dks_parse_arena_line("ER\tm10_00_00_00\tElden Ring m10_00_00_00\tMargit\t0\t10000800\t1039294502\t1039294602\t33.5\t1039294202\t1039294100\t8\t1039294110\t1039294112\t5 0 -25\t1039294702", &er) &&
                  er.er && er.warp_flag == 0 && er.defeated_flag == 10000800u && er.wave_flag == 1039294502u && er.pending_flag == 1039294602u &&
                  er.coop_flag == 1039294202u && er.beaten_flag == 1039294702u && strcmp(er.boss, "Margit") == 0,
              "an Elden Ring room's line: no F1 warp, its defeated and already-beaten flags");
        DksArena bare;
        CHECK(!dks_parse_arena_line("ER\tm10_00_00_00\tx\tMargit\t0\t10000800\t0\t0\t0", &bare), "an Elden Ring line without a wave warp is skipped");
        DksArena ds3;
        CHECK(dks_parse_arena_line("m30_00_00_00\tm12_01_00_00\tHigh Wall\tVordt\t1039295001\t13000800\t1039295051\t1039295451\t20", &ds3) && !ds3.er &&
                  ds3.defeated_flag == 13000800u, "a DS3 line stays a DS3 arena");
        CHECK(dks_arena_restores_boss(&er, 0) && !dks_arena_restores_boss(&er, 1) && !dks_arena_restores_boss(&er, -1) && !dks_arena_restores_boss(&ds3, 0),
              "the boss comes back after the run only in an Elden Ring room it wasn't beaten in before");
        CHECK(dks_arena_game_parse(NULL) == DKS_ARENAS_ER && dks_arena_game_parse("") == DKS_ARENAS_ER && dks_arena_game_parse("DS3") == DKS_ARENAS_DS3 &&
                  dks_arena_game_parse("any") == DKS_ARENAS_ANY, "arena choice: Elden Ring rooms by default");
        DksArena mix[3];
        memset(mix, 0, sizeof mix);
        strcpy(mix[0].boss, "Vordt"), mix[0].wave_flag = 1, mix[0].radius = 30;
        strcpy(mix[1].boss, "Margit"), mix[1].wave_flag = 2, mix[1].radius = 25, mix[1].er = 1;
        strcpy(mix[2].boss, "Godrick"), mix[2].wave_flag = 3, mix[2].radius = 35, mix[2].er = 1;
        int ds3_seen = 0, er_seen = 0;
        for (int i = 0; i < 100; i++) {
            int k = dks_pick_arena(mix, 3, "", &rng, DKS_ARENAS_ER);
            ds3_seen += k == 0, er_seen += k == 1 || k == 2;
        }
        CHECK(!ds3_seen && er_seen == 100, "Elden Ring rooms only, by default");
        CHECK(dks_pick_arena(mix, 3, "", &rng, DKS_ARENAS_DS3) == 0 && dks_pick_arena(mix, 3, "vordt", &rng, DKS_ARENAS_ER) == 0,
              "DS3 arenas on request, and a name match from either game");
        mix[1].wave_flag = mix[2].wave_flag = 0;
        CHECK(dks_pick_arena(mix, 3, "", &rng, DKS_ARENAS_ER) == 0, "no Elden Ring room built: a DS3 arena");
    }

    float c[3] = {10, 5, -3}, p[3];
    dks_ring_position(c, 8, 0, 4, 0, p);
    CHECK(fabsf(p[0] - 10) < 0.01f && fabsf(p[1] - 5.5f) < 0.01f && fabsf(p[2] - 5) < 0.01f, "ring start ahead (+Z)");
    dks_ring_position(c, 8, 1, 4, 0, p);
    CHECK(fabsf(p[0] - 18) < 0.01f && fabsf(p[2] + 3) < 0.01f, "quarter turn");
    CHECK(dks_wave_ring(4) == 6 && dks_wave_ring(30) == 15 && dks_wave_ring(60) == 22, "ring radius");

    uint32_t s = 0;
    CHECK(dks_rng_next(&s) != 0 && s != 0, "zero seed replaced");
    int in_range = 1;
    for (int i = 0; i < 1000; i++)
        if ((unsigned)dks_rng_below(&s, 7) >= 7)
            in_range = 0;
    CHECK(in_range && dks_rng_below(&s, 0) == 0, "below n");

    if (failures) {
        printf("test_waves: %d failure(s)\n", failures);
        return 1;
    }
    printf("test_waves: all passed\n");
    return 0;
}
