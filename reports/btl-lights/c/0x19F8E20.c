// 0x19F8E20 (FUN_1419f8e20) callee

undefined4 * FUN_1419f8e20(undefined4 *param_1)

{
  longlong *plVar1;
  longlong lVar2;
  longlong lVar3;
  ulonglong uVar4;
  longlong lVar5;
  uint uVar6;
  ulonglong uVar7;
  uint uVar8;
  
  if (param_1 == (undefined4 *)0x0) {
    return (undefined4 *)0x0;
  }
  if (*(char *)(param_1 + 6) == '\0') {
    uVar7 = 0;
    *(undefined1 *)(param_1 + 6) = 1;
    uVar4 = CONCAT44(*param_1,param_1[1]);
    if (uVar4 < 0x20000000d) {
      if (uVar4 < 0x200000008) {
        if (uVar4 < 0x200000001) {
          uVar8 = param_1[3];
          if (param_1[2] != 0) {
            do {
              uVar6 = (int)uVar7 + 1;
              plVar1 = (longlong *)((longlong)param_1 + uVar7 * 0x88 + (ulonglong)uVar8 + 0x4c);
              *plVar1 = (longlong)param_1 + *plVar1 + 0x3c;
              uVar7 = (ulonglong)uVar6;
            } while (uVar6 < (uint)param_1[2]);
          }
        }
        else {
          uVar7 = 0;
          lVar3 = (ulonglong)(uint)param_1[3] + 0x3c;
          if (param_1[2] != 0) {
            do {
              lVar5 = uVar7 * 200;
              plVar1 = (longlong *)((longlong)param_1 + lVar5 + 0x10 + lVar3);
              *plVar1 = (longlong)param_1 + *plVar1 + 0x3c;
              if (*(char *)((longlong)param_1 + lVar5 + 0xa8 + lVar3) == '\0') {
                *(undefined8 *)((longlong)param_1 + lVar5 + 0xb0 + lVar3) = 0;
              }
              else {
                lVar2 = *(longlong *)((longlong)param_1 + lVar5 + 0xb0 + lVar3);
                if (lVar2 != 0) {
                  *(longlong *)((longlong)param_1 + lVar5 + 0xb0 + lVar3) =
                       (longlong)param_1 + lVar2 + 0x3c;
                }
              }
              uVar8 = (int)uVar7 + 1;
              uVar7 = (ulonglong)uVar8;
            } while (uVar8 < (uint)param_1[2]);
            return param_1;
          }
        }
      }
      else {
        uVar7 = 0;
        lVar3 = (ulonglong)(uint)param_1[3] + 0x3c;
        if (param_1[2] != 0) {
          do {
            lVar5 = uVar7 * 0xd8;
            plVar1 = (longlong *)((longlong)param_1 + lVar5 + 0x10 + lVar3);
            *plVar1 = (longlong)param_1 + *plVar1 + 0x3c;
            if (*(char *)((longlong)param_1 + lVar5 + 0xa8 + lVar3) == '\0') {
              *(undefined8 *)((longlong)param_1 + lVar5 + 0xb0 + lVar3) = 0;
            }
            else {
              lVar2 = *(longlong *)((longlong)param_1 + lVar5 + 0xb0 + lVar3);
              if (lVar2 != 0) {
                *(longlong *)((longlong)param_1 + lVar5 + 0xb0 + lVar3) =
                     (longlong)param_1 + lVar2 + 0x3c;
              }
            }
            uVar8 = (int)uVar7 + 1;
            uVar7 = (ulonglong)uVar8;
          } while (uVar8 < (uint)param_1[2]);
          return param_1;
        }
      }
    }
    else {
      lVar3 = (ulonglong)(uint)param_1[3] + 0x3c;
      uVar7 = 0;
      if (uVar4 == 0x20000000f) {
        if (param_1[2] != 0) {
          do {
            lVar5 = uVar7 * 0xf0;
            plVar1 = (longlong *)((longlong)param_1 + lVar5 + 0x10 + lVar3);
            *plVar1 = (longlong)param_1 + *plVar1 + 0x3c;
            if (*(char *)((longlong)param_1 + lVar5 + 0xa8 + lVar3) == '\0') {
              *(undefined8 *)((longlong)param_1 + lVar5 + 0xb0 + lVar3) = 0;
            }
            else {
              lVar2 = *(longlong *)((longlong)param_1 + lVar5 + 0xb0 + lVar3);
              if (lVar2 != 0) {
                *(longlong *)((longlong)param_1 + lVar5 + 0xb0 + lVar3) =
                     (longlong)param_1 + lVar2 + 0x3c;
              }
            }
            uVar8 = (int)uVar7 + 1;
            uVar7 = (ulonglong)uVar8;
          } while (uVar8 < (uint)param_1[2]);
          return param_1;
        }
      }
      else if (param_1[2] != 0) {
        do {
          lVar5 = uVar7 * 0xe8;
          plVar1 = (longlong *)((longlong)param_1 + lVar5 + 0x10 + lVar3);
          *plVar1 = (longlong)param_1 + *plVar1 + 0x3c;
          if (*(char *)((longlong)param_1 + lVar5 + 0xa8 + lVar3) == '\0') {
            *(undefined8 *)((longlong)param_1 + lVar5 + 0xb0 + lVar3) = 0;
          }
          else {
            lVar2 = *(longlong *)((longlong)param_1 + lVar5 + 0xb0 + lVar3);
            if (lVar2 != 0) {
              *(longlong *)((longlong)param_1 + lVar5 + 0xb0 + lVar3) =
                   (longlong)param_1 + lVar2 + 0x3c;
            }
          }
          uVar8 = (int)uVar7 + 1;
          uVar7 = (ulonglong)uVar8;
        } while (uVar8 < (uint)param_1[2]);
        return param_1;
      }
    }
  }
  return param_1;
}


