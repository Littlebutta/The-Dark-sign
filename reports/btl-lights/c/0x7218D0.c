// 0x7218D0 (FUN_1407218d0) caller of 0xE06310

/* WARNING: Globals starting with '_' overlap smaller symbols at the same address */

longlong FUN_1407218d0(undefined8 param_1,longlong param_2,undefined4 param_3)

{
  undefined8 uVar1;
  undefined4 uVar2;
  undefined8 uVar3;
  
  uVar3 = 0xfffffffffffffffe;
  FUN_14011dcd0(param_2);
  *(undefined1 *)(param_2 + 0x28) = 1;
  uVar2 = 1;
  if (_DAT_143d8dc78 == 0) {
    uVar1 = FUN_141ec4940(0x143d62571);
    FUN_141ebcd00(&UNK_1429ccaa0,0xb4,&UNK_1432980b8,uVar1,uVar2,uVar3);
  }
  FUN_140e06310(_DAT_143d8dc78,param_2,param_1,param_3);
  return param_2;
}


