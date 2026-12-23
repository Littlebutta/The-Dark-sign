// 0x1A29480 (FUN_141a29480) callee

/* WARNING: Globals starting with '_' overlap smaller symbols at the same address */

void FUN_141a29480(longlong param_1,undefined8 *param_2,undefined8 param_3,undefined4 param_4)

{
  undefined8 *puVar1;
  int iVar2;
  undefined8 *puStackX_10;
  
  if (param_2 != (undefined8 *)0x0) {
    func_0x000141aef5d0(param_2,param_4,param_3,param_4,0xfffffffffffffffe);
    puStackX_10 = param_2;
    if ((char)param_3 == '\0') {
      if (*(char *)(param_2 + 0x1c) == '\0') {
        func_0x000141ebd720(param_2 + 1);
        FUN_141a2cd10(param_1 + 0x18,&puStackX_10);
        puVar1 = puStackX_10;
        if (puStackX_10 != (undefined8 *)0x0) {
          iVar2 = func_0x000141ebd760(puStackX_10 + 1);
          if (iVar2 == 1) {
            (**(code **)*puVar1)(puVar1);
          }
          else if (iVar2 < 1) {
            FUN_141ebcd00(0,0xab,&UNK_143299510);
          }
        }
      }
      else {
        func_0x000141ebd720(param_2 + 1);
        FUN_141a2cd10(param_1 + 0x38,&puStackX_10);
        puVar1 = puStackX_10;
        if (puStackX_10 != (undefined8 *)0x0) {
          iVar2 = func_0x000141ebd760(puStackX_10 + 1);
          if (iVar2 == 1) {
            (**(code **)*puVar1)(puVar1);
          }
          else if (iVar2 < 1) {
            FUN_141ebcd00(0,0xab,&UNK_143299510);
          }
        }
      }
      _DAT_1447f6854 = _DAT_1447f6854 + 1;
      *(int *)(param_2 + 0x1a) = _DAT_1447f6854;
    }
    else {
      func_0x000141f0c800(param_1 + 0x58,0xffffffff);
      if (*(char *)(param_2 + 0x1c) == '\0') {
        func_0x000141ebd720(param_2 + 1);
        FUN_141a2cd10(param_1 + 0x18,&puStackX_10);
        puVar1 = puStackX_10;
        if (puStackX_10 != (undefined8 *)0x0) {
          iVar2 = func_0x000141ebd760(puStackX_10 + 1);
          if (iVar2 == 1) {
            (**(code **)*puVar1)(puVar1);
          }
          else if (iVar2 < 1) {
            FUN_141ebcd00(0,0xab,&UNK_143299510);
          }
        }
      }
      else {
        func_0x000141ebd720(param_2 + 1);
        FUN_141a2cd10(param_1 + 0x38,&puStackX_10);
        puVar1 = puStackX_10;
        if (puStackX_10 != (undefined8 *)0x0) {
          iVar2 = func_0x000141ebd760(puStackX_10 + 1);
          if (iVar2 == 1) {
            (**(code **)*puVar1)(puVar1);
          }
          else if (iVar2 < 1) {
            FUN_141ebcd00(0,0xab,&UNK_143299510);
          }
        }
      }
      _DAT_1447f6854 = _DAT_1447f6854 + 1;
      *(int *)(param_2 + 0x1a) = _DAT_1447f6854;
      func_0x000141f0c840(param_1 + 0x58);
    }
  }
  return;
}


