#include "bossrush.h"

#include <stdio.h>
#include <string.h>

static int failures;
#define CHECK(cond) do { if (!(cond)) { printf("FAIL %s:%d %s\n", __FILE__, __LINE__, #cond); failures++; } } while (0)

static DksRushInput look(uint64_t now, int loaded, int hp, int request, int defeated)
{
    DksRushInput in = {now, loaded, hp, request, defeated, 0, -1};
    return in;
}

int main(void)
{
    /* Modes. */
    CHECK(dks_rush_parse_mode("DS3") == DKS_RUSH_DS3 && dks_rush_parse_mode("er") == DKS_RUSH_ER && dks_rush_parse_mode("Both") == DKS_RUSH_BOTH);
    CHECK(dks_rush_parse_mode("") == 0 && dks_rush_parse_mode("off") == 0 && dks_rush_parse_mode(NULL) == 0);

    /* Lines. */
    DksRushBoss b[8];
    CHECK(dks_rush_parse_ds3_line("m30_00_00_00\tm45_01_00_00\tHigh Wall of Lothric\tVordt of the Boreal Valley\t1039292400\t1039290600\r\n", &b[0]));
    CHECK(b[0].game == DKS_RUSH_DS3 && b[0].request_flag == 1039292400u && b[0].defeated_flag == 1039290600u && !strcmp(b[0].name, "Vordt of the Boreal Valley")
          && !strcmp(b[0].map, "m30_00_00_00"));
    CHECK(!dks_rush_parse_ds3_line("m30_00_00_00\tm45_01_00_00\tHigh Wall\tVordt\t1039292400", &b[7])); /* an older list: no defeated flag */
    CHECK(!dks_rush_parse_ds3_line("# DS3 map\tElden Ring slot\tmap name\tboss\twarp\tdefeated", &b[7]));
    CHECK(dks_rush_parse_er_line("m10_00_00_00\tMargit, the Fell Omen\t10000850\t1039296000\n", &b[1]));
    CHECK(b[1].game == DKS_RUSH_ER && b[1].defeated_flag == 10000850u && b[1].request_flag == 1039296000u && !strcmp(b[1].name, "Margit, the Fell Omen"));
    CHECK(!dks_rush_parse_er_line("m10_00_00_00\tMargit\t10000850", &b[7]));
    for (int i = 2; i < 6; i++) {
        b[i] = i % 2 ? b[1] : b[0];
        b[i].request_flag += i;
    }

    /* Orders: only the mode's bosses, every one once, the same for a seed, another for another seed. */
    int o1[8], o2[8], o3[8];
    int n = dks_rush_order(b, 6, DKS_RUSH_BOTH, 42, o1, 8);
    CHECK(n == 6);
    int seen[6] = {0};
    for (int i = 0; i < n; i++)
        seen[o1[i]]++;
    for (int i = 0; i < 6; i++)
        CHECK(seen[i] == 1);
    CHECK(dks_rush_order(b, 6, DKS_RUSH_BOTH, 42, o2, 8) == 6 && !memcmp(o1, o2, sizeof o1[0] * 6));
    int differs = 0;
    for (uint64_t seed = 1; seed < 20 && !differs; seed++) {
        dks_rush_order(b, 6, DKS_RUSH_BOTH, seed, o3, 8);
        differs = memcmp(o1, o3, sizeof o1[0] * 6) != 0;
    }
    CHECK(differs);
    n = dks_rush_order(b, 6, DKS_RUSH_ER, 7, o3, 8);
    CHECK(n == 3);
    for (int i = 0; i < n; i++)
        CHECK(b[o3[i]].game == DKS_RUSH_ER);
    CHECK(dks_rush_order(b, 6, DKS_RUSH_DS3, 7, o3, 8) == 3);

    /* The machine: two bosses. */
    DksRush r;
    dks_rush_begin(&r, 0, 0, 1000);
    CHECK(r.state == DKS_RUSH_OFF);
    dks_rush_begin(&r, 2, 0, 1000);
    CHECK(r.state == DKS_RUSH_WAITING);
    DksRushInput in = look(1500, 0, 0, -1, -1); /* title screen */
    CHECK(dks_rush_step(&r, &in) == DKS_RUSH_NOTHING);
    in = look(2000, 1, 500, 0, 1);
    CHECK(dks_rush_step(&r, &in) == DKS_RUSH_NOTHING); /* loaded: waits a moment */
    in = look(2000 + DKS_RUSH_START_DELAY, 1, 500, 0, 1);
    CHECK(dks_rush_step(&r, &in) == DKS_RUSH_SET_REQUEST && r.state == DKS_RUSH_WARPING);
    in = look(9000, 1, 500, 1, 1);
    CHECK(dks_rush_step(&r, &in) == DKS_RUSH_NOTHING && r.state == DKS_RUSH_WARPING);
    in = look(9500, 1, 500, 0, 0); /* the event took the request and brought the boss back */
    CHECK(dks_rush_step(&r, &in) == DKS_RUSH_NOTHING && r.state == DKS_RUSH_LOADING);
    in = look(10000, 0, 0, 0, 0); /* loading screen */
    dks_rush_step(&r, &in);
    in = look(20000, 1, 500, 0, 0);
    dks_rush_step(&r, &in);
    in = look(22000, 1, 500, 0, 0);
    dks_rush_step(&r, &in);
    CHECK(r.state == DKS_RUSH_FIGHTING);
    /* Death: back into the room once up again. */
    in = look(30000, 1, 0, 0, 0);
    CHECK(dks_rush_step(&r, &in) == DKS_RUSH_SAVE && r.state == DKS_RUSH_DIED && r.deaths == 1 && r.index == 0);
    in = look(31000, 0, 0, 0, 0);
    dks_rush_step(&r, &in);
    in = look(40000, 1, 500, 0, 0);
    CHECK(dks_rush_step(&r, &in) == DKS_RUSH_NOTHING);
    in = look(40000 + DKS_RUSH_UP_DELAY, 1, 500, 0, 0);
    CHECK(dks_rush_step(&r, &in) == DKS_RUSH_SET_REQUEST && r.index == 0);
    in = look(45000, 1, 500, 0, 0);
    dks_rush_step(&r, &in);
    in = look(46000, 1, 500, 0, 0);
    dks_rush_step(&r, &in);
    in = look(48000, 1, 500, 0, 0);
    dks_rush_step(&r, &in);
    CHECK(r.state == DKS_RUSH_FIGHTING);
    /* Won: waits for "next boss" at a grace, however long the player rests. */
    in = look(60000, 1, 500, 0, 1);
    CHECK(dks_rush_step(&r, &in) == DKS_RUSH_SAVE && r.state == DKS_RUSH_WON && r.index == 1);
    in = look(61000, 1, 500, 0, 0);
    in.next_requested = 1; /* too soon: the banner */
    CHECK(dks_rush_step(&r, &in) == DKS_RUSH_NOTHING);
    in = look(60000 + DKS_RUSH_NEXT_DELAY + 300000, 1, 500, 0, 0);
    CHECK(dks_rush_step(&r, &in) == DKS_RUSH_NOTHING && r.state == DKS_RUSH_WON);
    in.next_requested = 1;
    CHECK(dks_rush_step(&r, &in) == DKS_RUSH_SET_REQUEST && r.state == DKS_RUSH_WARPING);
    /* A warp nobody takes: one more try, then skipped (and the run is done). */
    uint64_t t = 60000 + DKS_RUSH_NEXT_DELAY + 300000 + DKS_RUSH_WARP_TIMEOUT;
    in = look(t, 1, 500, 1, 0);
    CHECK(dks_rush_step(&r, &in) == DKS_RUSH_SET_REQUEST);
    in = look(t + DKS_RUSH_WARP_TIMEOUT, 1, 500, 1, 0);
    CHECK(dks_rush_step(&r, &in) == DKS_RUSH_FAILED_WARP && r.state == DKS_RUSH_DONE && r.index == 2);
    /* The last boss falling ends the run at once. */
    dks_rush_begin(&r, 1, 0, 1000);
    r.state = DKS_RUSH_FIGHTING;
    in = look(5000, 1, 500, 0, 1);
    CHECK(dks_rush_step(&r, &in) == DKS_RUSH_SAVE && r.state == DKS_RUSH_WON);
    in = look(5500, 1, 500, 0, 1);
    CHECK(dks_rush_step(&r, &in) == DKS_RUSH_SAVE && r.state == DKS_RUSH_DONE);

    /* Resume at the second boss; skip and retry from the menu. */
    dks_rush_begin(&r, 3, 1, 1000);
    CHECK(r.state == DKS_RUSH_WAITING && r.index == 1);
    dks_rush_skip(&r, 50000);
    CHECK(r.index == 2 && r.state == DKS_RUSH_WAITING);
    in = look(50500, 1, 500, 0, 0);
    CHECK(dks_rush_step(&r, &in) == DKS_RUSH_SET_REQUEST && r.index == 2); /* a skip warps on the next look */
    dks_rush_retry(&r, 60000);
    in = look(60500, 1, 500, 0, 0);
    CHECK(dks_rush_step(&r, &in) == DKS_RUSH_SET_REQUEST && r.index == 2);
    dks_rush_skip(&r, 70000);
    CHECK(r.state == DKS_RUSH_DONE);
    dks_rush_begin(&r, 3, 3, 1000);
    CHECK(r.state == DKS_RUSH_DONE);

    /* Refight a beaten boss for runes: back to the time between bosses, the run's place unchanged. */
    dks_rush_begin(&r, 4, 2, 101000);
    CHECK(!dks_rush_refight(&r, 0, 101000)); /* not between bosses */
    r.state = DKS_RUSH_WON;
    CHECK(!dks_rush_refight(&r, 2, 102000) && !dks_rush_refight(&r, -1, 102000)); /* not beaten yet */
    CHECK(dks_rush_refight(&r, 1, 102000) && dks_rush_position(&r) == 1 && r.state == DKS_RUSH_WAITING);
    in = look(102500, 1, 500, 0, 1);
    CHECK(dks_rush_step(&r, &in) == DKS_RUSH_SET_REQUEST && r.index == 2 && dks_rush_position(&r) == 1);
    in = look(103000, 1, 500, 0, 1);
    dks_rush_step(&r, &in); /* request taken */
    in = look(104000, 1, 500, 0, 0);
    dks_rush_step(&r, &in);
    in = look(106000, 1, 500, 0, 0);
    dks_rush_step(&r, &in);
    CHECK(r.state == DKS_RUSH_FIGHTING);
    in = look(109000, 1, 500, 0, 1);
    CHECK(dks_rush_step(&r, &in) == DKS_RUSH_SAVE && r.state == DKS_RUSH_WON && r.index == 2 && r.refight == -1);
    in = look(109500, 1, 500, 0, 1);
    in.next_requested = 1;
    CHECK(dks_rush_step(&r, &in) == DKS_RUSH_SET_REQUEST && dks_rush_position(&r) == 2); /* "next boss" counts at once */
    /* A refight after the whole run: it comes back to DONE. */
    dks_rush_begin(&r, 2, 2, 1000);
    CHECK(dks_rush_refight(&r, 0, 1000));
    dks_rush_skip(&r, 1500);
    CHECK(r.state == DKS_RUSH_DONE && r.index == 2 && r.refight == -1);

    /* Co-op: a partner went on (shared flags): follow them; an older shared place is ignored. */
    dks_rush_begin(&r, 5, 2, 1000);
    r.state = DKS_RUSH_WON;
    r.since = 1000;
    in = look(9000, 1, 500, 0, 1);
    in.shared_index = 1;
    CHECK(dks_rush_step(&r, &in) == DKS_RUSH_NOTHING && r.state == DKS_RUSH_WON);
    in.shared_index = 3;
    CHECK(dks_rush_step(&r, &in) == DKS_RUSH_SET_REQUEST && r.index == 3);

    if (!failures)
        printf("bossrush: all checks passed\n");
    return failures != 0;
}
