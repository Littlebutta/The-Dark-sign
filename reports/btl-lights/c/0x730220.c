// 0x730220 FUN_140730220

/* WARNING: Globals starting with '_' overlap smaller symbols at the same address */

void FUN_140730220(undefined8 param_1,undefined4 param_2)

{
  undefined8 uVar1;
  char cVar2;
  undefined8 uVar3;
  longlong lVar4;
  undefined8 *puVar5;
  undefined2 *puVar6;
  undefined1 auStack_b8 [32];
  uint uStack_98;
  undefined1 uStack_94;
  uint auStack_90 [2];
  undefined8 uStack_88;
  longlong *plStack_80;
  undefined2 uStack_78;
  undefined6 uStack_76;
  undefined8 uStack_68;
  ulonglong uStack_60;
  undefined1 uStack_58;
  longlong *plStack_50;
  undefined2 uStack_48;
  undefined6 uStack_46;
  undefined8 uStack_38;
  ulonglong uStack_30;
  ulonglong uStack_20;
  
  lVar4 = _DAT_1447f67c8;
  uStack_88 = 0xfffffffffffffffe;
  uStack_20 = _DAT_143c61e20 ^ (ulonglong)auStack_b8;
  if (_DAT_1447f67c8 != 0) {
    FUN_140537850(param_1,&uStack_98);
    auStack_90[0] = uStack_98;
    if (((uStack_98 >> 0x18) - 0x32 < 0x27) && (uStack_98 >> 0x18 != 0x3c)) {
      cVar2 = FUN_140679510(&uStack_98);
      if (cVar2 != '\0') {
        cVar2 = FUN_140679460(&uStack_98);
        if (cVar2 == '\0') {
          if ((uStack_98 >> 0x18) - 0x32 < 0x27) {
            auStack_90[0] = uStack_98 & 0xf;
          }
          else {
            auStack_90[0] = 0;
          }
          auStack_90[0] =
               ((uStack_98 >> 0x10 & 0xff) << 8 | uStack_98 >> 8 & 0xff) << 8 |
               (uStack_98 >> 0x18) << 0x18 | auStack_90[0];
        }
      }
    }
    uVar1 = *(undefined8 *)(lVar4 + 0xc518);
    uVar3 = FUN_1401b75c0(auStack_90,&plStack_50);
    lVar4 = FUN_14011dac0(uVar3,&UNK_142a947d8,param_2);
    puVar5 = (undefined8 *)FUN_14011df00(lVar4,auStack_90,uStack_94);
    plStack_80 = (longlong *)*puVar5;
    uStack_60 = 7;
    uStack_68 = 0;
    uStack_78 = 0;
    FUN_14011df30(&plStack_80,lVar4,0,0xffffffffffffffff);
    uStack_58 = *(undefined1 *)(lVar4 + 0x28);
    if (7 < uStack_30) {
      (**(code **)(*plStack_50 + 0x68))(plStack_50,CONCAT62(uStack_46,uStack_48));
    }
    uStack_30 = 7;
    uStack_38 = 0;
    uStack_48 = 0;
    puVar6 = &uStack_78;
    if (7 < uStack_60) {
      puVar6 = (undefined2 *)CONCAT62(uStack_76,uStack_78);
    }
    FUN_141a2c640(uVar1,puVar6,0);
    if (7 < uStack_60) {
      (**(code **)(*plStack_80 + 0x68))(plStack_80,CONCAT62(uStack_76,uStack_78));
    }
    uStack_60 = 7;
    uStack_68 = 0;
    uStack_78 = 0;
  }
  FUN_1424feae0(uStack_20 ^ (ulonglong)auStack_b8);
  return;
}


