// 0x1A47740 (FUN_141a47740) callee

/* WARNING: Globals starting with '_' overlap smaller symbols at the same address */

void FUN_141a47740(longlong param_1,short *param_2)

{
  longlong *plVar1;
  undefined8 *puVar2;
  int iVar3;
  undefined8 *puVar4;
  longlong *plVar5;
  longlong lVar6;
  
  *(undefined1 *)(param_1 + 0x330) = 1;
  if (*param_2 == 0) {
    lVar6 = 0;
  }
  else {
    lVar6 = -1;
    do {
      lVar6 = lVar6 + 1;
    } while (param_2[lVar6] != 0);
  }
  FUN_14011b190(param_1 + 0x338,param_2,lVar6);
  plVar1 = *(longlong **)(_DAT_1447f67c8 + 0xcf18);
  if (plVar1 != (longlong *)0x0) {
    plVar5 = (longlong *)(param_1 + 0x340);
    if (7 < *(ulonglong *)(param_1 + 0x358)) {
      plVar5 = (longlong *)*plVar5;
    }
    puVar4 = (undefined8 *)(**(code **)(*plVar1 + 8))(plVar1,plVar5);
    puVar2 = *(undefined8 **)(param_1 + 0x368);
    if (puVar2 != puVar4) {
      if (puVar2 != (undefined8 *)0x0) {
        iVar3 = func_0x000141ebd760(puVar2 + 1);
        if (iVar3 == 1) {
          (**(code **)*puVar2)(puVar2);
        }
        else if (iVar3 < 1) {
          FUN_141ebcd00(0,0xab,&UNK_143299510);
        }
        *(undefined8 *)(param_1 + 0x368) = 0;
      }
      *(undefined8 **)(param_1 + 0x368) = puVar4;
      if (puVar4 != (undefined8 *)0x0) {
        func_0x000141ebd720(puVar4 + 1);
      }
    }
  }
  if (*(longlong *)(param_1 + 0x368) == 0) {
    puVar4 = (undefined8 *)func_0x0001419eaef0(_DAT_1447f6400,0);
    puVar2 = *(undefined8 **)(param_1 + 0x368);
    if (puVar2 != puVar4) {
      if (puVar2 != (undefined8 *)0x0) {
        iVar3 = func_0x000141ebd760(puVar2 + 1);
        if (iVar3 == 1) {
          (**(code **)*puVar2)(puVar2);
        }
        else if (iVar3 < 1) {
          FUN_141ebcd00(0,0xab,&UNK_143299510);
        }
        *(undefined8 *)(param_1 + 0x368) = 0;
      }
      *(undefined8 **)(param_1 + 0x368) = puVar4;
      if (puVar4 != (undefined8 *)0x0) {
        func_0x000141ebd720(puVar4 + 1);
      }
    }
  }
  *(undefined1 *)(param_1 + 0x331) = 1;
  return;
}


