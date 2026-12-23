// 0x72ED70 (FUN_14072ed70) callee

/* WARNING: Globals starting with '_' overlap smaller symbols at the same address */

void FUN_14072ed70(longlong param_1)

{
  float fVar1;
  float fVar2;
  longlong lVar3;
  undefined8 uVar4;
  longlong *plVar5;
  char cVar6;
  float *pfVar7;
  undefined8 uVar8;
  longlong lVar9;
  undefined8 *puVar10;
  undefined2 *puVar11;
  float fVar12;
  float fVar13;
  float fVar14;
  float fVar15;
  float fVar16;
  float fVar17;
  float fVar18;
  float fVar19;
  undefined1 auStack_158 [32];
  uint *puStack_138;
  undefined4 uStack_130;
  uint uStack_128;
  undefined1 uStack_124;
  undefined8 uStack_118;
  undefined8 uStack_110;
  float fStack_108;
  float fStack_104;
  float fStack_100;
  float fStack_fc;
  float fStack_f8;
  float fStack_f4;
  float fStack_f0;
  float fStack_ec;
  undefined8 uStack_e8;
  uint auStack_e0 [2];
  undefined8 uStack_d8;
  undefined8 uStack_d0;
  undefined8 uStack_c8;
  undefined8 uStack_c0;
  undefined8 uStack_b8;
  float fStack_b0;
  float fStack_ac;
  longlong *plStack_98;
  undefined2 uStack_90;
  undefined6 uStack_8e;
  undefined8 uStack_80;
  ulonglong uStack_78;
  undefined1 uStack_70;
  ulonglong uStack_68;
  undefined *puStack_30;
  
  puStack_30 = &UNK_14072ed82;
  func_0x0001406628a0(*(undefined8 *)(param_1 + 8));
  lVar3 = *(longlong *)(*(longlong *)(param_1 + 8) + 0x88);
  if (lVar3 == 0) {
    return;
  }
  uStack_e8 = 0xfffffffffffffffe;
  uStack_68 = _DAT_143c61e20 ^ (ulonglong)auStack_158;
  lVar9 = *(longlong *)(*(longlong *)(param_1 + 8) + 0x48);
  if (lVar9 == 0) {
    uStack_d8 = _DAT_1430b5b70;
    uStack_d0 = _UNK_1430b5b78;
    fStack_f8 = _DAT_1430b5b90;
    fStack_f4 = _UNK_1430b5b94;
    fStack_f0 = _UNK_1430b5b98;
    fStack_ec = _UNK_1430b5b9c;
    fStack_108 = _DAT_1430b5b80;
    fStack_104 = _UNK_1430b5b84;
    fStack_100 = _UNK_1430b5b88;
    fStack_fc = _UNK_1430b5b8c;
  }
  else {
    uStack_d8 = *(longlong **)(lVar9 + 0x920);
    uStack_d0 = *(undefined8 *)(lVar9 + 0x928);
    fStack_f8 = *(float *)(lVar9 + 0x940);
    fStack_f4 = *(float *)(lVar9 + 0x944);
    fStack_f0 = *(float *)(lVar9 + 0x948);
    fStack_ec = *(float *)(lVar9 + 0x94c);
    fStack_108 = *(float *)(lVar9 + 0x930);
    fStack_104 = *(float *)(lVar9 + 0x934);
    fStack_100 = *(float *)(lVar9 + 0x938);
    fStack_fc = *(float *)(lVar9 + 0x93c);
  }
  uStack_b8 = CONCAT44(fStack_f4,fStack_f8);
  _fStack_b0 = CONCAT44(fStack_ec,fStack_f0);
  uStack_c8 = CONCAT44(fStack_104,fStack_108);
  uStack_c0 = CONCAT44(fStack_fc,fStack_100);
  uStack_118 = uStack_d8;
  uStack_110 = uStack_d0;
  pfVar7 = (float *)func_0x0001406628a0();
  fVar1 = pfVar7[2];
  fVar19 = pfVar7[1];
  fVar2 = *pfVar7;
  uStack_d8 = _DAT_1430b5b70;
  plVar5 = uStack_d8;
  uStack_c8 = CONCAT44(_UNK_1430b5b84,_DAT_1430b5b80);
  uStack_b8 = CONCAT44(_UNK_1430b5b94,_DAT_1430b5b90);
  uStack_d0._0_4_ = (float)_UNK_1430b5b78;
  uStack_d0 = CONCAT44(fVar2,(float)uStack_d0);
  uStack_c0 = CONCAT44(fVar19,_UNK_1430b5b88);
  _fStack_b0 = CONCAT44(fVar1,_UNK_1430b5b98);
  uStack_d8._0_4_ = SUB84(_DAT_1430b5b70,0);
  uStack_d8._4_4_ = (float)((ulonglong)_DAT_1430b5b70 >> 0x20);
  fVar12 = (float)uStack_d0 * fStack_f8;
  fVar13 = (float)uStack_d0 * fStack_f4;
  fVar14 = (float)uStack_d0 * fStack_f0;
  fVar15 = (float)uStack_d0 * fStack_ec;
  fVar16 = _DAT_1430b5b80 * (float)uStack_118 + _UNK_1430b5b84 * fStack_108 +
           _UNK_1430b5b88 * fStack_f8 + fVar19 * _DAT_144809710;
  fVar17 = _DAT_1430b5b80 * uStack_118._4_4_ + _UNK_1430b5b84 * fStack_104 +
           _UNK_1430b5b88 * fStack_f4 + fVar19 * fRam0000000144809714;
  fVar18 = _DAT_1430b5b80 * (float)uStack_110 + _UNK_1430b5b84 * fStack_100 +
           _UNK_1430b5b88 * fStack_f0 + fVar19 * fRam0000000144809718;
  fVar19 = _DAT_1430b5b80 * uStack_110._4_4_ + _UNK_1430b5b84 * fStack_fc +
           _UNK_1430b5b88 * fStack_ec + fVar19 * fRam000000014480971c;
  fStack_f8 = (float)uStack_118 * _DAT_1430b5b90 + fStack_108 * _UNK_1430b5b94 +
              fStack_f8 * _UNK_1430b5b98 + fVar1 * _DAT_144809710;
  fStack_f4 = uStack_118._4_4_ * _DAT_1430b5b90 + fStack_104 * _UNK_1430b5b94 +
              fStack_f4 * _UNK_1430b5b98 + fVar1 * fRam0000000144809714;
  fStack_f0 = (float)uStack_110 * _DAT_1430b5b90 + fStack_100 * _UNK_1430b5b94 +
              fStack_f0 * _UNK_1430b5b98 + fVar1 * fRam0000000144809718;
  fStack_ec = uStack_110._4_4_ * _DAT_1430b5b90 + fStack_fc * _UNK_1430b5b94 +
              fStack_ec * _UNK_1430b5b98 + fVar1 * fRam000000014480971c;
  uStack_118 = (longlong *)
               CONCAT44((float)uStack_d8 * uStack_118._4_4_ + uStack_d8._4_4_ * fStack_104 + fVar13
                        + fVar2 * fRam0000000144809714,
                        (float)uStack_d8 * (float)uStack_118 + uStack_d8._4_4_ * fStack_108 + fVar12
                        + fVar2 * _DAT_144809710);
  uStack_110 = CONCAT44((float)uStack_d8 * uStack_110._4_4_ + uStack_d8._4_4_ * fStack_fc + fVar15 +
                        fVar2 * fRam000000014480971c,
                        (float)uStack_d8 * (float)uStack_110 + uStack_d8._4_4_ * fStack_100 + fVar14
                        + fVar2 * fRam0000000144809718);
  fStack_108 = fVar16;
  fStack_104 = fVar17;
  fStack_100 = fVar18;
  fStack_fc = fVar19;
  uStack_d8 = plVar5;
  if (lVar3 != 0) {
    FUN_140537850(param_1,&uStack_128);
    auStack_e0[0] = uStack_128;
    if (((uStack_128 >> 0x18) - 0x32 < 0x27) && (uStack_128 >> 0x18 != 0x3c)) {
      cVar6 = FUN_140679510(&uStack_128);
      if (cVar6 != '\0') {
        cVar6 = FUN_140679460(&uStack_128);
        if (cVar6 == '\0') {
          if ((uStack_128 >> 0x18) - 0x32 < 0x27) {
            auStack_e0[0] = uStack_128 & 0xf;
          }
          else {
            auStack_e0[0] = 0;
          }
          auStack_e0[0] =
               ((uStack_128 >> 0x10 & 0xff) << 8 | uStack_128 >> 8 & 0xff) << 8 |
               (uStack_128 >> 0x18) << 0x18 | auStack_e0[0];
        }
      }
    }
    lVar3 = *(longlong *)(lVar3 + 0xa0);
    if ((lVar3 != 0) && (_DAT_1447f67c8 != 0)) {
      uVar4 = *(undefined8 *)(_DAT_1447f67c8 + 0xc518);
      uVar8 = FUN_1401b75c0(auStack_e0,&uStack_d8);
      lVar9 = FUN_14011dac0(uVar8,&UNK_142a947d8,0);
      puVar10 = (undefined8 *)FUN_14011df00(lVar9,auStack_e0,uStack_124);
      plStack_98 = (longlong *)*puVar10;
      uStack_78 = 7;
      uStack_80 = 0;
      uStack_90 = 0;
      FUN_14011df30(&plStack_98,lVar9,0,0xffffffffffffffff);
      uStack_70 = *(undefined1 *)(lVar9 + 0x28);
      if (7 < uStack_b8) {
        (**(code **)(*uStack_d8 + 0x68))(uStack_d8,uStack_d0);
      }
      uStack_b8 = 7;
      uStack_c0 = 0;
      uStack_d0 = uStack_d0 & 0xffffffffffff0000;
      auStack_e0[1] = 1;
      auStack_e0[0] = 1;
      puVar11 = &uStack_90;
      if (7 < uStack_78) {
        puVar11 = (undefined2 *)CONCAT62(uStack_8e,uStack_90);
      }
      uStack_130 = 0;
      puStack_138 = auStack_e0;
      FUN_141a29690(uVar4,puVar11,lVar3,&uStack_118);
      if (7 < uStack_78) {
        (**(code **)(*plStack_98 + 0x68))(plStack_98,CONCAT62(uStack_8e,uStack_90));
      }
      uStack_78 = 7;
      uStack_80 = 0;
      uStack_90 = 0;
    }
  }
  FUN_1424feae0(uStack_68 ^ (ulonglong)auStack_158);
  return;
}


