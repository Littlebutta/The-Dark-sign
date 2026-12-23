// 0x666B40 (FUN_140666b40) caller of 0x7218D0

/* WARNING: Globals starting with '_' overlap smaller symbols at the same address */

void FUN_140666b40(longlong param_1)

{
  undefined8 *puVar1;
  code *pcVar2;
  bool bVar3;
  ushort *puVar4;
  ushort *puVar5;
  ushort *puVar6;
  char cVar7;
  uint uVar8;
  uint *puVar9;
  undefined8 uVar10;
  longlong lVar11;
  longlong **pplVar12;
  ulonglong uVar13;
  undefined *puVar14;
  uint uVar15;
  undefined2 *puVar16;
  longlong *plVar17;
  undefined8 *puVar18;
  uint uVar19;
  undefined1 auStack_198 [32];
  uint auStack_178 [2];
  undefined8 uStack_170;
  uint auStack_168 [2];
  uint auStack_160 [2];
  uint auStack_158 [2];
  longlong *plStack_150;
  ushort *puStack_148;
  ushort *puStack_140;
  undefined8 uStack_138;
  undefined1 auStack_130 [8];
  undefined8 uStack_128;
  longlong *plStack_120;
  undefined2 uStack_118;
  undefined6 uStack_116;
  undefined8 uStack_108;
  ulonglong uStack_100;
  longlong *plStack_f0;
  undefined2 uStack_e8;
  undefined6 uStack_e6;
  undefined8 uStack_d8;
  ulonglong uStack_d0;
  undefined1 uStack_c8;
  undefined4 uStack_c0;
  undefined4 uStack_bc;
  ulonglong uStack_b8;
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
  
  uStack_128 = 0xfffffffffffffffe;
  uStack_30 = _DAT_143c61e20 ^ (ulonglong)auStack_198;
  FUN_1401b9390(*(undefined8 *)(param_1 + 8),auStack_178);
  FUN_1401b76e0(auStack_178,auStack_130);
  FUN_140276520(auStack_178,&plStack_60);
  FUN_1401b75c0(auStack_178,&plStack_90);
  plStack_f0 = (longlong *)FUN_141ebdec0();
  puVar9 = (uint *)(**(code **)(*plStack_f0 + 0x18))(plStack_f0,auStack_160,0);
  if ((*puVar9 >> 5 & 1) == 0) {
    FUN_141ebcd00(0,0x3e,&UNK_1430b2390);
  }
  uStack_d0 = 7;
  uStack_d8 = 0;
  uStack_e8 = 0;
  uStack_c8 = 1;
  if (*(longlong *)(*(longlong *)(param_1 + 8) + 0x28) == 0) {
    uStack_c0 = 0xffffffff;
    uStack_b8 = 0;
    FUN_140d2da60(&uStack_c0,
                  ((auStack_178[0] >> 0x18) * 100 + (auStack_178[0] >> 0x10 & 0xff)) * 10000);
    auStack_168[0] = auStack_178[0] >> 0x18;
    auStack_158[0] = auStack_178[0] >> 0x10 & 0xff;
    func_0x000140d2da10(&uStack_c0,auStack_168,auStack_158);
    uVar19 = 0;
    if (0x26 < (auStack_178[0] >> 0x18) - 0x32) {
      uVar19 = auStack_178[0] & 0xff;
    }
    uVar19 = FUN_14029a960(auStack_168[0],auStack_158[0],auStack_178[0] >> 8 & 0xff,uVar19);
    uVar15 = 0;
    puVar18 = (undefined8 *)(param_1 + 0xd0);
    do {
      plStack_150 = &uStack_170;
      uStack_170 = CONCAT44(uStack_170._4_4_,uVar19);
      uVar10 = uStack_170;
      uStack_170._3_1_ = (byte)(uVar19 >> 0x18);
      uVar8 = 0;
      if (0x26 < uStack_170._3_1_ - 0x32) {
        uVar8 = uVar19 >> 0x10 & 0xff;
      }
      auStack_160[0] = ((uint)uStack_170._3_1_ << 8 | uVar8) << 0x10 | (uVar15 % 100) * 100;
      uStack_170 = uVar10;
      FUN_140b611e0(&plStack_120,auStack_160,0);
      puVar16 = &uStack_118;
      if (7 < uStack_100) {
        puVar16 = (undefined2 *)CONCAT62(uStack_116,uStack_118);
      }
      if (_DAT_143d62178 == 0) {
        FUN_141ebcd00(&UNK_1429d4200,0xaa,&UNK_1432980b8,&UNK_1429d4108);
      }
      uVar10 = FUN_1401f2420(_DAT_143d62178,puVar16);
      *puVar18 = uVar10;
      if (7 < uStack_100) {
        (**(code **)(*plStack_120 + 0x68))(plStack_120,CONCAT62(uStack_116,uStack_118));
      }
      uStack_100 = 7;
      uStack_108 = 0;
      uStack_118 = 0;
      uVar15 = uVar15 + 1;
      puVar18 = puVar18 + 1;
    } while (uVar15 < 10);
    auStack_160[0] = 0;
    FUN_140b611e0(&plStack_120,auStack_160,6);
    puVar16 = &uStack_118;
    if (7 < uStack_100) {
      puVar16 = (undefined2 *)CONCAT62(uStack_116,uStack_118);
    }
    if (_DAT_143d62178 == 0) {
      FUN_141ebcd00(&UNK_1429d4200,0xaa,&UNK_1432980b8,&UNK_1429d4108);
    }
    uVar10 = FUN_1401f2420(_DAT_143d62178,puVar16,0);
    *(undefined8 *)(param_1 + 0x120) = uVar10;
    if (7 < uStack_100) {
      (**(code **)(*plStack_120 + 0x68))(plStack_120,CONCAT62(uStack_116,uStack_118));
    }
    uStack_100 = 7;
    uStack_108 = 0;
    uStack_118 = 0;
    plStack_150 = (longlong *)FUN_141ebdec0();
    puVar9 = (uint *)(**(code **)(*plStack_150 + 0x18))(plStack_150,auStack_160,0);
    if ((*puVar9 >> 5 & 1) == 0) {
      FUN_141ebcd00(0,0x3e,&UNK_1430b2390);
    }
    puStack_148 = (ushort *)0x0;
    puStack_140 = (ushort *)0x0;
    uStack_138 = 0;
    cVar7 = FUN_140d55ff0(&plStack_150);
    if ((cVar7 != '\0') && (puStack_148 != puStack_140)) {
      uVar13 = (longlong)puStack_140 - (longlong)puStack_148 >> 2;
      lVar11 = param_1 + 0x128;
      puVar4 = puStack_148;
      puVar5 = puStack_140;
      if ((ulonglong)(*(longlong *)(param_1 + 0x140) - *(longlong *)(param_1 + 0x130) >> 3) < uVar13
         ) {
        if (0x1fffffffffffffff < uVar13) {
          FUN_1424d67c0(&UNK_14327ead0);
          pcVar2 = (code *)swi(3);
          (*pcVar2)();
          return;
        }
        FUN_140612c50(lVar11);
        puVar4 = puStack_148;
        puVar5 = puStack_140;
      }
      while( true ) {
        puVar6 = puStack_140;
        bVar3 = puVar4 == puStack_140;
        puStack_140 = puVar5;
        if (bVar3) break;
        auStack_160[0] = (uint)*puVar4;
        FUN_140b611e0(&plStack_120,auStack_160,7);
        puVar16 = &uStack_118;
        if (7 < uStack_100) {
          puVar16 = (undefined2 *)CONCAT62(uStack_116,uStack_118);
        }
        if (_DAT_143d62178 == 0) {
          FUN_141ebcd00(&UNK_1429d4200,0xaa,&UNK_1432980b8,&UNK_1429d4108);
        }
        uVar10 = FUN_1401f2420(_DAT_143d62178,puVar16,0);
        puVar18 = *(undefined8 **)(param_1 + 0x138);
        uStack_170 = uVar10;
        if ((&uStack_170 < puVar18) &&
           (puVar1 = *(undefined8 **)(param_1 + 0x130), puVar1 <= &uStack_170)) {
          if (puVar18 == *(undefined8 **)(param_1 + 0x140)) {
            FUN_140669770(lVar11,1);
          }
          if (*(undefined8 **)(param_1 + 0x138) != (undefined8 *)0x0) {
            **(undefined8 **)(param_1 + 0x138) =
                 *(undefined8 *)
                  (*(longlong *)(param_1 + 0x130) +
                  ((longlong)auStack_178 + (8 - (longlong)puVar1) >> 3) * 8);
          }
        }
        else {
          if (puVar18 == *(undefined8 **)(param_1 + 0x140)) {
            FUN_140669770(lVar11,1);
          }
          if (*(undefined8 **)(param_1 + 0x138) != (undefined8 *)0x0) {
            **(undefined8 **)(param_1 + 0x138) = uVar10;
          }
        }
        *(longlong *)(param_1 + 0x138) = *(longlong *)(param_1 + 0x138) + 8;
        if (7 < uStack_100) {
          (**(code **)(*plStack_120 + 0x68))(plStack_120,CONCAT62(uStack_116,uStack_118));
        }
        uStack_100 = 7;
        uStack_108 = 0;
        uStack_118 = 0;
        puVar4 = puVar4 + 2;
        puVar5 = puStack_140;
        puStack_140 = puVar6;
      }
    }
    if (puStack_148 != (ushort *)0x0) {
      (**(code **)(*plStack_150 + 0x68))();
      puStack_148 = (ushort *)0x0;
      puStack_140 = (ushort *)0x0;
      uStack_138 = 0;
    }
    cVar7 = func_0x000140721510(uVar19 >> 0x18,uVar19 >> 0x10 & 0xff);
    if (cVar7 != '\0') {
      uVar19 = 0;
      puVar18 = (undefined8 *)(param_1 + 0x148);
      do {
        auStack_160[0] = uVar19 & 0xffff;
        FUN_140b611e0(&plStack_120,auStack_160,8);
        puVar16 = &uStack_118;
        if (7 < uStack_100) {
          puVar16 = (undefined2 *)CONCAT62(uStack_116,uStack_118);
        }
        if (_DAT_143d62178 == 0) {
          FUN_141ebcd00(&UNK_1429d4200,0xaa,&UNK_1432980b8,&UNK_1429d4108);
        }
        uVar10 = FUN_1401f2420(_DAT_143d62178,puVar16,0);
        *puVar18 = uVar10;
        if (7 < uStack_100) {
          (**(code **)(*plStack_120 + 0x68))(plStack_120,CONCAT62(uStack_116,uStack_118));
        }
        uStack_100 = 7;
        uStack_108 = 0;
        uStack_118 = 0;
        uVar19 = uVar19 + 1;
        puVar18 = puVar18 + 1;
      } while (uVar19 < 5);
    }
  }
  uStack_170._0_4_ = auStack_178[0];
  if (((((auStack_178[0] >> 0x18) - 0x32 < 0x27) && (auStack_178[0] >> 0x18 != 0x3c)) &&
      (cVar7 = FUN_140679510(auStack_178), cVar7 != '\0')) &&
     (cVar7 = FUN_140679460(auStack_178), cVar7 == '\0')) {
    if ((auStack_178[0] >> 0x18) - 0x32 < 0x27) {
      uStack_170._0_4_ = auStack_178[0] & 0xf;
    }
    else {
      uStack_170._0_4_ = 0;
    }
    uStack_170._0_4_ =
         ((auStack_178[0] >> 0x10 & 0xff) << 8 | auStack_178[0] >> 8 & 0xff) << 8 |
         (auStack_178[0] >> 0x18) << 0x18 | (uint)uStack_170;
  }
  lVar11 = FUN_1407218d0(&uStack_170,&plStack_120,0);
  plVar17 = (longlong *)(lVar11 + 8);
  if (7 < *(ulonglong *)(lVar11 + 0x20)) {
    plVar17 = (longlong *)*plVar17;
  }
  if (_DAT_143d62178 == 0) {
    FUN_141ebcd00(&UNK_1429d4200,0xaa,&UNK_1432980b8,&UNK_1429d4108);
  }
  uVar10 = FUN_1401f0ac0(_DAT_143d62178,plVar17);
  *(undefined8 *)(param_1 + 0x170) = uVar10;
  if (7 < uStack_100) {
    (**(code **)(*plStack_120 + 0x68))(plStack_120,CONCAT62(uStack_116,uStack_118));
  }
  uStack_100 = 7;
  uStack_108 = 0;
  uStack_118 = 0;
  lVar11 = FUN_140721970(&uStack_170,&plStack_120,0);
  plVar17 = (longlong *)(lVar11 + 8);
  if (7 < *(ulonglong *)(lVar11 + 0x20)) {
    plVar17 = (longlong *)*plVar17;
  }
  if (_DAT_143d62178 == 0) {
    FUN_141ebcd00(&UNK_1429d4200,0xaa,&UNK_1432980b8,&UNK_1429d4108);
  }
  uVar10 = FUN_1401f1f70(_DAT_143d62178,plVar17);
  *(undefined8 *)(param_1 + 0x178) = uVar10;
  if (7 < uStack_100) {
    (**(code **)(*plStack_120 + 0x68))(plStack_120,CONCAT62(uStack_116,uStack_118));
  }
  uStack_100 = 7;
  uStack_108 = 0;
  uStack_118 = 0;
  *(undefined1 *)(param_1 + 0xb78) = 1;
  uVar10 = FUN_140c35ab0(auStack_178);
  *(undefined8 *)(param_1 + 0x180) = uVar10;
  FUN_140c35e80(uVar10,*(undefined8 *)(param_1 + 0x40));
  auStack_168[0] = auStack_178[0];
  if ((((auStack_178[0] >> 0x18) - 0x32 < 0x27) &&
      (cVar7 = FUN_140679510(auStack_178), cVar7 != '\0')) &&
     (cVar7 = FUN_140679460(auStack_178), cVar7 == '\0')) {
    if ((auStack_178[0] >> 0x18) - 0x32 < 0x27) {
      auStack_168[0] = auStack_178[0] & 0xf;
    }
    else {
      auStack_168[0] = 0;
    }
    auStack_168[0] =
         ((auStack_178[0] >> 0x10 & 0xff) << 8 | auStack_178[0] >> 8 & 0xff) << 8 |
         (auStack_178[0] >> 0x18) << 0x18 | auStack_168[0];
  }
  if (_DAT_143d8dc78 == 0) {
    uVar10 = FUN_141ec4940(0x143d62571);
    FUN_141ebcd00(&UNK_1429ccaa0,0xb4,&UNK_1432980b8,uVar10);
  }
  FUN_140e06140(_DAT_143d8dc78,&plStack_f0,auStack_168,0);
  puVar16 = &uStack_e8;
  if (7 < uStack_d0) {
    puVar16 = (undefined2 *)CONCAT62(uStack_e6,uStack_e8);
  }
  if (_DAT_143d62178 == 0) {
    FUN_141ebcd00(&UNK_1429d4200,0xaa,&UNK_1432980b8,&UNK_1429d4108);
  }
  uVar10 = FUN_1401f09a0(_DAT_143d62178,puVar16,0);
  *(undefined8 *)(param_1 + 0x188) = uVar10;
  auStack_168[0] = auStack_178[0];
  lVar11 = FUN_1407223d0(auStack_168,&plStack_120);
  plVar17 = (longlong *)(lVar11 + 8);
  if (7 < *(ulonglong *)(lVar11 + 0x20)) {
    plVar17 = (longlong *)*plVar17;
  }
  FUN_14011d9b0(&plStack_f0,&UNK_142a7fba8,plVar17);
  if (7 < uStack_100) {
    (**(code **)(*plStack_120 + 0x68))(plStack_120,CONCAT62(uStack_116,uStack_118));
  }
  uStack_100 = 7;
  uStack_108 = 0;
  uStack_118 = 0;
  puVar16 = &uStack_e8;
  if (7 < uStack_d0) {
    puVar16 = (undefined2 *)CONCAT62(uStack_e6,uStack_e8);
  }
  if (_DAT_143d62178 == 0) {
    FUN_141ebcd00(&UNK_1429d4200,0xaa,&UNK_1432980b8,&UNK_1429d4108);
  }
  uVar10 = FUN_1401f4ca0(_DAT_143d62178,puVar16,0,0);
  *(undefined8 *)(param_1 + 400) = uVar10;
  cVar7 = func_0x000140e586c0();
  if (cVar7 != '\0') {
    lVar11 = FUN_1407223d0(auStack_168,&plStack_120);
    plVar17 = (longlong *)(lVar11 + 8);
    if (7 < *(ulonglong *)(lVar11 + 0x20)) {
      plVar17 = (longlong *)*plVar17;
    }
    FUN_14011d9b0(&plStack_f0,&UNK_142a7fbe0,plVar17);
    if (7 < uStack_100) {
      (**(code **)(*plStack_120 + 0x68))(plStack_120,CONCAT62(uStack_116,uStack_118));
    }
    uStack_100 = 7;
    uStack_108 = 0;
    uStack_118 = 0;
    puVar16 = &uStack_e8;
    if (7 < uStack_d0) {
      puVar16 = (undefined2 *)CONCAT62(uStack_e6,uStack_e8);
    }
    if (_DAT_143d62178 == 0) {
      FUN_141ebcd00(&UNK_1429d4200,0xaa,&UNK_1432980b8,&UNK_1429d4108);
    }
    uVar10 = FUN_1401f4b70(_DAT_143d62178,puVar16,0,0);
    *(undefined8 *)(param_1 + 0xb80) = uVar10;
  }
  uVar15 = auStack_178[0] >> 0x10 & 0xff;
  uVar19 = auStack_178[0] >> 0x18;
  cVar7 = func_0x000140721510(uVar19,uVar15);
  if (cVar7 == '\0') goto code_r0x0001406675e7;
  if (uVar19 == 0xf) {
    if (1 < uVar15) goto code_r0x000140667574;
code_r0x000140667567:
    puVar14 = &UNK_142a828f0;
  }
  else {
    if ((uVar19 == 0x10) || (uVar19 == 0x11)) {
      if (uVar15 != 0) goto code_r0x000140667574;
      goto code_r0x000140667567;
    }
    if ((uVar19 == 0x12) && (uVar15 == 0)) goto code_r0x000140667567;
code_r0x000140667574:
    puVar14 = &UNK_142a28b10;
  }
  puVar16 = &uStack_88;
  if (7 < uStack_70) {
    puVar16 = (undefined2 *)CONCAT62(uStack_86,uStack_88);
  }
  FUN_14011d9b0(&plStack_f0,puVar14,puVar16);
  puVar16 = &uStack_e8;
  if (7 < uStack_d0) {
    puVar16 = (undefined2 *)CONCAT62(uStack_e6,uStack_e8);
  }
  if (_DAT_143d62178 == 0) {
    FUN_141ebcd00(&UNK_1429d4200,0xaa,&UNK_1432980b8,&UNK_1429d4108);
  }
  uVar10 = FUN_1401f2d60(_DAT_143d62178,puVar16,0,0);
  *(undefined8 *)(param_1 + 0x198) = uVar10;
code_r0x0001406675e7:
  if ((*(longlong *)(*(longlong *)(param_1 + 8) + 0x28) != 0) &&
     ((0x26 < (auStack_178[0] >> 0x18) - 0x32 || ((auStack_178[0] & 0xf) == 0)))) {
    uStack_170._0_4_ = auStack_178[0];
    cVar7 = FUN_140679510(&uStack_170);
    if ((cVar7 != '\0') && (cVar7 = FUN_140679460(&uStack_170), cVar7 == '\0')) {
      if (((uint)uStack_170 >> 0x18) - 0x32 < 0x27) {
        uVar19 = (uint)uStack_170 & 0xf;
      }
      else {
        uVar19 = 0;
      }
      uStack_170._0_4_ =
           (((uint)uStack_170 >> 0x10 & 0xff) << 8 | (uint)uStack_170 >> 8 & 0xff) << 8 |
           ((uint)uStack_170 >> 0x18) << 0x18 | uVar19;
    }
    lVar11 = FUN_140721e20(&uStack_170,&plStack_120);
    plVar17 = (longlong *)(lVar11 + 8);
    if (7 < *(ulonglong *)(lVar11 + 0x20)) {
      plVar17 = (longlong *)*plVar17;
    }
    if (_DAT_143d62178 == 0) {
      FUN_141ebcd00(&UNK_1429d4200,0xaa,&UNK_1432980b8,&UNK_1429d4108);
    }
    uVar10 = FUN_1401f3440(_DAT_143d62178,plVar17,0);
    *(undefined8 *)(param_1 + 0x1a0) = uVar10;
    if (7 < uStack_100) {
      (**(code **)(*plStack_120 + 0x68))(plStack_120,CONCAT62(uStack_116,uStack_118));
    }
    uStack_100 = 7;
    uStack_108 = 0;
    uStack_118 = 0;
  }
  if ((0x26 < (auStack_178[0] >> 0x18) - 0x32) || ((auStack_178[0] & 0xf) == 0)) {
    uStack_170._0_4_ = auStack_178[0];
    cVar7 = FUN_140679510(&uStack_170);
    if ((cVar7 != '\0') && (cVar7 = FUN_140679460(&uStack_170), cVar7 == '\0')) {
      if (((uint)uStack_170 >> 0x18) - 0x32 < 0x27) {
        uVar19 = (uint)uStack_170 & 0xf;
      }
      else {
        uVar19 = 0;
      }
      uStack_170._0_4_ =
           (((uint)uStack_170 >> 0x10 & 0xff) << 8 | (uint)uStack_170 >> 8 & 0xff) << 8 |
           ((uint)uStack_170 >> 0x18) << 0x18 | uVar19;
    }
    lVar11 = FUN_140721d90(&uStack_170,&plStack_120);
    plVar17 = (longlong *)(lVar11 + 8);
    if (7 < *(ulonglong *)(lVar11 + 0x20)) {
      plVar17 = (longlong *)*plVar17;
    }
    if (_DAT_143d62178 == 0) {
      FUN_141ebcd00(&UNK_1429d4200,0xaa,&UNK_1432980b8,&UNK_1429d4108);
    }
    uVar10 = FUN_1401f30e0(_DAT_143d62178,plVar17,0);
    *(undefined8 *)(param_1 + 0x1a8) = uVar10;
    if (7 < uStack_100) {
      (**(code **)(*plStack_120 + 0x68))(plStack_120,CONCAT62(uStack_116,uStack_118));
    }
    uStack_100 = 7;
    uStack_108 = 0;
    uStack_118 = 0;
  }
  cVar7 = func_0x000140721510(auStack_178[0] >> 0x18,auStack_178[0] >> 0x10 & 0xff);
  uVar19 = auStack_178[0];
  if (cVar7 != '\0') {
    auStack_168[0] = auStack_178[0];
    plStack_150 = (longlong *)CONCAT44(plStack_150._4_4_,0xffffffff);
    puStack_148 = (ushort *)0x0;
    if ((auStack_178[0] >> 0x18) - 0x32 < 0x27) {
      uVar15 = auStack_178[0] & 0xf;
    }
    else {
      uVar15 = auStack_178[0] & 0xff;
    }
    FUN_140d32d80(&plStack_150,
                  (((auStack_178[0] >> 0x18) * 100 + (auStack_178[0] >> 0x10 & 0xff)) * 100 +
                  (auStack_178[0] >> 8 & 0xff)) * 100 + uVar15);
    if ((puStack_148 != (ushort *)0x0) && (*(int *)puStack_148 != 0)) {
      FUN_14063ddb0(&plStack_150,auStack_160);
      auStack_168[0] = uVar19;
      if (auStack_160[0] != 0xffffffff) {
        auStack_168[0] = auStack_160[0];
      }
    }
    lVar11 = FUN_1401b75c0(auStack_168,&uStack_c0);
    plVar17 = (longlong *)(lVar11 + 8);
    if (7 < *(ulonglong *)(lVar11 + 0x20)) {
      plVar17 = (longlong *)*plVar17;
    }
    lVar11 = FUN_14018edd0(&plStack_120,&UNK_142a7c130,plVar17);
    plVar17 = (longlong *)(lVar11 + 8);
    if (7 < *(ulonglong *)(lVar11 + 0x20)) {
      plVar17 = (longlong *)*plVar17;
    }
    if (_DAT_143d8aa48 == 0) {
      uVar10 = FUN_141ec4940(0x143d682ec);
      FUN_141ebcd00(&UNK_1429ccaa0,0xb4,&UNK_1432980b8,uVar10);
    }
    uVar10 = FUN_140d92450(_DAT_143d8aa48,plVar17,0,0);
    *(undefined8 *)(param_1 + 0x1b8) = uVar10;
    if (7 < uStack_100) {
      (**(code **)(*plStack_120 + 0x68))(plStack_120,CONCAT62(uStack_116,uStack_118));
    }
    uStack_100 = 7;
    uStack_108 = 0;
    uStack_118 = 0;
    if (7 < uStack_a0) {
      (**(code **)(*(longlong *)CONCAT44(uStack_bc,uStack_c0) + 0x68))
                ((longlong *)CONCAT44(uStack_bc,uStack_c0),uStack_b8);
    }
    uStack_a0 = 7;
    uStack_a8 = 0;
    uStack_b8 = uStack_b8 & 0xffffffffffff0000;
    if (_DAT_143d8aa48 == 0) {
      uVar10 = FUN_141ec4940(0x143d682ec);
      FUN_141ebcd00(&UNK_1429ccaa0,0xb4,&UNK_1432980b8,uVar10);
    }
    func_0x000140d92770(_DAT_143d8aa48,param_1 + 0xb88);
  }
  lVar11 = FUN_140722130(auStack_178,&plStack_120);
  plVar17 = (longlong *)(lVar11 + 8);
  if (7 < *(ulonglong *)(lVar11 + 0x20)) {
    plVar17 = (longlong *)*plVar17;
  }
  if (_DAT_143d62178 == 0) {
    FUN_141ebcd00(&UNK_1429d4200,0xaa,&UNK_1432980b8,&UNK_1429d4108);
  }
  uVar10 = FUN_1401f3d60(_DAT_143d62178,plVar17,0);
  *(undefined8 *)(param_1 + 0x1c8) = uVar10;
  if (7 < uStack_100) {
    (**(code **)(*plStack_120 + 0x68))(plStack_120,CONCAT62(uStack_116,uStack_118));
  }
  uStack_100 = 7;
  uStack_108 = 0;
  uStack_118 = 0;
  if (0x26 < (auStack_178[0] >> 0x18) - 0x32) {
    lVar11 = FUN_1407221c0(auStack_178,&plStack_120);
    plVar17 = (longlong *)(lVar11 + 8);
    if (7 < *(ulonglong *)(lVar11 + 0x20)) {
      plVar17 = (longlong *)*plVar17;
    }
    if (_DAT_143d62178 == 0) {
      FUN_141ebcd00(&UNK_1429d4200,0xaa,&UNK_1432980b8,&UNK_1429d4108);
    }
    uVar10 = FUN_1401f4580(_DAT_143d62178,plVar17,0,0);
    *(undefined8 *)(param_1 + 0x1d0) = uVar10;
    if (7 < uStack_100) {
      (**(code **)(*plStack_120 + 0x68))(plStack_120,CONCAT62(uStack_116,uStack_118));
    }
  }
  uStack_100 = 7;
  uStack_108 = 0;
  uStack_118 = 0;
  uVar10 = FUN_1401b9390(*(undefined8 *)(param_1 + 8),auStack_160);
  pplVar12 = (longlong **)FUN_140721c50(uVar10,&plStack_120);
  uStack_c8 = *(undefined1 *)(pplVar12 + 5);
  if (&plStack_f0 != pplVar12) {
    (**(code **)(**pplVar12 + 8))();
    (**(code **)(*plStack_f0 + 8))();
    FUN_14011df30(&plStack_f0,pplVar12,0,0xffffffffffffffff);
  }
  if (7 < uStack_100) {
    (**(code **)(*plStack_120 + 0x68))(plStack_120,CONCAT62(uStack_116,uStack_118));
  }
  uStack_100 = 7;
  uStack_108 = 0;
  uStack_118 = 0;
  puVar16 = &uStack_e8;
  if (7 < uStack_d0) {
    puVar16 = (undefined2 *)CONCAT62(uStack_e6,uStack_e8);
  }
  if (_DAT_143d62178 == 0) {
    FUN_141ebcd00(&UNK_1429d4200,0xaa,&UNK_1432980b8,&UNK_1429d4108);
  }
  uVar10 = FUN_1401f27a0(_DAT_143d62178,puVar16,0,0);
  *(undefined8 *)(param_1 + 0x1e0) = uVar10;
  uVar10 = FUN_1401b9390(*(undefined8 *)(param_1 + 8),auStack_160);
  pplVar12 = (longlong **)FUN_140721cf0(uVar10,&plStack_120);
  uStack_c8 = *(undefined1 *)(pplVar12 + 5);
  if (&plStack_f0 != pplVar12) {
    (**(code **)(**pplVar12 + 8))();
    (**(code **)(*plStack_f0 + 8))();
    FUN_14011df30(&plStack_f0,pplVar12,0,0xffffffffffffffff);
  }
  if (7 < uStack_100) {
    (**(code **)(*plStack_120 + 0x68))(plStack_120,CONCAT62(uStack_116,uStack_118));
  }
  uStack_100 = 7;
  uStack_108 = 0;
  uStack_118 = 0;
  puVar16 = &uStack_e8;
  if (7 < uStack_d0) {
    puVar16 = (undefined2 *)CONCAT62(uStack_e6,uStack_e8);
  }
  if (_DAT_143d62178 == 0) {
    FUN_141ebcd00(&UNK_1429d4200,0xaa,&UNK_1432980b8,&UNK_1429d4108);
  }
  uVar10 = FUN_1401f27a0(_DAT_143d62178,puVar16,0,0);
  *(undefined8 *)(param_1 + 0x1e8) = uVar10;
  uStack_170._0_4_ = auStack_178[0];
  uVar19 = auStack_178[0] >> 0x18;
  if ((((uVar19 < 0x3e) && ((0x20000f0012700000U >> ((ulonglong)uVar19 & 0x3f) & 1) != 0)) &&
      (uVar19 - 0x32 < 0x27)) &&
     ((((auStack_178[0] & 0xf) == 0 && (cVar7 = FUN_140679510(&uStack_170), cVar7 != '\0')) &&
      (cVar7 = FUN_140679460(&uStack_170), cVar7 == '\0')))) {
    if (((uint)uStack_170 >> 0x18) - 0x32 < 0x27) {
      uVar19 = (uint)uStack_170 & 0xf;
    }
    else {
      uVar19 = 0;
    }
    uStack_170._0_4_ =
         (((uint)uStack_170 >> 0x10 & 0xff) << 8 | (uint)uStack_170 >> 8 & 0xff) << 8 |
         ((uint)uStack_170 >> 0x18) << 0x18 | uVar19;
  }
  pplVar12 = (longlong **)FUN_140721bb0(&uStack_170,&plStack_120);
  uStack_c8 = *(undefined1 *)(pplVar12 + 5);
  if (&plStack_f0 != pplVar12) {
    (**(code **)(**pplVar12 + 8))();
    (**(code **)(*plStack_f0 + 8))();
    FUN_14011df30(&plStack_f0,pplVar12,0,0xffffffffffffffff);
  }
  if (7 < uStack_100) {
    (**(code **)(*plStack_120 + 0x68))(plStack_120,CONCAT62(uStack_116,uStack_118));
  }
  uStack_100 = 7;
  uStack_108 = 0;
  uStack_118 = 0;
  puVar16 = &uStack_e8;
  if (7 < uStack_d0) {
    puVar16 = (undefined2 *)CONCAT62(uStack_e6,uStack_e8);
  }
  if (_DAT_143d62178 == 0) {
    FUN_141ebcd00(&UNK_1429d4200,0xaa,&UNK_1432980b8,&UNK_1429d4108);
  }
  uVar10 = FUN_1401f27a0(_DAT_143d62178,puVar16,0,0);
  *(undefined8 *)(param_1 + 0x1f0) = uVar10;
  lVar11 = FUN_140722250(auStack_178,&plStack_120);
  plVar17 = (longlong *)(lVar11 + 8);
  if (7 < *(ulonglong *)(lVar11 + 0x20)) {
    plVar17 = (longlong *)*plVar17;
  }
  if (_DAT_143d62178 == 0) {
    FUN_141ebcd00(&UNK_1429d4200,0xaa,&UNK_1432980b8,&UNK_1429d4108);
  }
  uVar10 = FUN_1401f4210(_DAT_143d62178,plVar17,0);
  *(undefined8 *)(param_1 + 0x1c0) = uVar10;
  if (7 < uStack_100) {
    (**(code **)(*plStack_120 + 0x68))(plStack_120,CONCAT62(uStack_116,uStack_118));
  }
  uStack_100 = 7;
  uStack_108 = 0;
  uStack_118 = 0;
  if (lRam0000000143d83118 == 0) {
    uVar10 = FUN_141ec4940(0x143d70258);
    FUN_141ebcd00(&UNK_1429ccaa0,0xb4,&UNK_1432980b8,uVar10);
  }
  FUN_140cdeb70(lRam0000000143d83118,auStack_178);
  lVar11 = *(longlong *)(param_1 + 8);
  if ((((*(longlong *)(lVar11 + 0x28) == 0) ||
       (cVar7 = func_0x0001406622e0(lVar11 + 0x34), cVar7 == '\0')) ||
      ((*(uint *)(lVar11 + 0x34) & 0xf) == 0)) &&
     (FUN_140d2fbb0(&uStack_c0,*(longlong *)(param_1 + 8) + 0x34), uStack_b8 != 0)) {
    *(undefined4 *)(param_1 + 0x364) = *(undefined4 *)(uStack_b8 + 0x14);
  }
  if ((-1 < *(int *)(param_1 + 0x364)) && (*(char *)(param_1 + 0x360) == '\0')) {
    *(undefined1 *)(param_1 + 0x360) = 1;
    if (_DAT_143d8ad68 == 0) {
      uVar10 = FUN_141ec4940(0x143d61e69);
      FUN_141ebcd00(&UNK_1429ccaa0,0xb4,&UNK_1432980b8,uVar10);
    }
    FUN_140da7ff0(_DAT_143d8ad68,*(undefined4 *)(param_1 + 0x364));
  }
  if (7 < uStack_d0) {
    (**(code **)(*plStack_f0 + 0x68))(plStack_f0,CONCAT62(uStack_e6,uStack_e8));
  }
  uStack_d0 = 7;
  uStack_d8 = 0;
  uStack_e8 = 0;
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
  FUN_1424feae0(uStack_30 ^ (ulonglong)auStack_198);
  return;
}


