#include <assert.h>
#include <stdio.h>
#include <string.h>

#include "runmode.h"

int main(void)
{
    /* Offered only to a loaded new character that hasn't answered, with run mode on and no answer pending. */
    assert(dks_runmode_should_offer(1, 0, 5, 0));
    assert(dks_runmode_should_offer(1, 0, 1, 0));
    assert(!dks_runmode_should_offer(1, 0, 10, 0));
    assert(!dks_runmode_should_offer(1, 0, 0, 0));
    assert(!dks_runmode_should_offer(1, 0, 5, 1));
    assert(!dks_runmode_should_offer(1, 0, 5, -1));
    assert(!dks_runmode_should_offer(0, 0, 5, 0));
    assert(!dks_runmode_should_offer(1, 1, 5, 0));

    char buf[256];
    DksRunChoice c = {1, 0, 1, 1, 123456789012ull};
    assert(dks_runmode_format(buf, sizeof buf, "new", &c, NULL) > 0);
    assert(strcmp(buf, "{\"Action\":\"new\",\"Seed\":123456789012,\"Items\":true,\"CrossGameItems\":false,\"Enemies\":true,\"Bosses\":true}\n") == 0);
    assert(dks_runmode_format(buf, sizeof buf, "join", NULL, "0K3F-9QXA") > 0);
    assert(strcmp(buf, "{\"Action\":\"join\",\"Code\":\"0K3F-9QXA\"}\n") == 0);
    assert(dks_runmode_format(buf, sizeof buf, "join", NULL, "x\"}") < 0);   /* nothing that breaks the JSON */
    assert(dks_runmode_format(buf, sizeof buf, "off", NULL, NULL) > 0);
    assert(dks_runmode_format(buf, 8, "off", NULL, NULL) < 0);
    assert(dks_runmode_format(buf, sizeof buf, "what", NULL, NULL) < 0);
    puts("test_runmode: all checks passed");
    return 0;
}
