// 0xE06310 refers to utf16 "map_dlc2:/%s/%s/%s_%04d.btl" at site 0xE063A7

/* WARNING: Globals starting with '_' overlap smaller symbols at the same address */

void FUN_140e06310(undefined8 param_1,undefined8 *param_2,undefined8 param_3,undefined4 param_4)

{
  char cVar1;
  longlong lVar2;
  undefined8 *puVar3;
  longlong *plVar4;
  undefined2 *puVar5;
  undefined1 auStack_f8 [32];
  undefined2 *puStack_d8;
  undefined4 uStack_d0;
  undefined8 uStack_c8;
  longlong *plStack_c0;
  undefined2 uStack_b8;
  undefined6 uStack_b6;
  undefined8 uStack_a8;
  ulonglong uStack_a0;
  longlong *plStack_90;
  undefined2 uStack_88;
  undefined6 uStack_86;
  undefined8 uStack_78;
  ulonglong uStack_70;
  longlong *plStack_60;
  undefined2 uStack_58;
  undefined6 uStack_56;
  undefined8 uStack_48;
  ulonglong uStack_40;
  ulonglong uStack_30;
  
  uStack_c8 = 0xfffffffffffffffe;
  uStack_30 = _DAT_143c61e20 ^ (ulonglong)auStack_f8;
  FUN_1401b75c0(param_3,&plStack_c0);
  cVar1 = FUN_140e09fa0(param_1,param_3);
  uStack_d0 = param_4;
  if (cVar1 == '\0') {
    lVar2 = FUN_140276520(param_3,&plStack_90);
    puStack_d8 = &uStack_b8;
    if (7 < uStack_a0) {
      puStack_d8 = (undefined2 *)CONCAT62(uStack_b6,uStack_b8);
    }
    puVar5 = &uStack_b8;
    if (7 < uStack_a0) {
      puVar5 = (undefined2 *)CONCAT62(uStack_b6,uStack_b8);
    }
    plVar4 = (longlong *)(lVar2 + 8);
    if (7 < *(ulonglong *)(lVar2 + 0x20)) {
      plVar4 = (longlong *)*plVar4;
    }
    puVar3 = (undefined8 *)FUN_14018edd0(&plStack_60,&UNK_142bdce60,plVar4,puVar5);
    *(undefined1 *)(param_2 + 5) = *(undefined1 *)(puVar3 + 5);
    if (param_2 != puVar3) {
      (**(code **)(*(longlong *)*puVar3 + 8))();
      (**(code **)(*(longlong *)*param_2 + 8))();
      FUN_14011df30(param_2,puVar3,0,0xffffffffffffffff);
    }
    if (7 < uStack_40) {
      (**(code **)(*plStack_60 + 0x68))(plStack_60,CONCAT62(uStack_56,uStack_58));
    }
    uStack_40 = 7;
    uStack_48 = 0;
    uStack_58 = 0;
    if (7 < uStack_70) {
      (**(code **)(*plStack_90 + 0x68))(plStack_90,CONCAT62(uStack_86,uStack_88));
    }
    uStack_70 = 7;
    uStack_78 = 0;
    uStack_88 = 0;
  }
  else {
    lVar2 = FUN_140276520(param_3,&plStack_60);
    puStack_d8 = &uStack_b8;
    if (7 < uStack_a0) {
      puStack_d8 = (undefined2 *)CONCAT62(uStack_b6,uStack_b8);
    }
    puVar5 = &uStack_b8;
    if (7 < uStack_a0) {
      puVar5 = (undefined2 *)CONCAT62(uStack_b6,uStack_b8);
    }
    plVar4 = (longlong *)(lVar2 + 8);
    if (7 < *(ulonglong *)(lVar2 + 0x20)) {
      plVar4 = (longlong *)*plVar4;
    }
    puVar3 = (undefined8 *)FUN_14018edd0(&plStack_90,&UNK_142bdce28,plVar4,puVar5);
    *(undefined1 *)(param_2 + 5) = *(undefined1 *)(puVar3 + 5);
    if (param_2 != puVar3) {
      (**(code **)(*(longlong *)*puVar3 + 8))();
      (**(code **)(*(longlong *)*param_2 + 8))();
      FUN_14011df30(param_2,puVar3,0,0xffffffffffffffff);
    }
    if (7 < uStack_70) {
      (**(code **)(*plStack_90 + 0x68))(plStack_90,CONCAT62(uStack_86,uStack_88));
    }
    uStack_70 = 7;
    uStack_78 = 0;
    uStack_88 = 0;
    if (7 < uStack_40) {
      (**(code **)(*plStack_60 + 0x68))(plStack_60,CONCAT62(uStack_56,uStack_58));
    }
    uStack_40 = 7;
    uStack_48 = 0;
    uStack_58 = 0;
  }
  if (7 < uStack_a0) {
    (**(code **)(*plStack_c0 + 0x68))(plStack_c0,CONCAT62(uStack_b6,uStack_b8));
  }
  uStack_a0 = 7;
  uStack_a8 = 0;
  uStack_b8 = 0;
  FUN_1424feae0(uStack_30 ^ (ulonglong)auStack_f8);
  return;
}


