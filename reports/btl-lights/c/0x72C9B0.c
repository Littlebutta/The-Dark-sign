// 0x72C9B0 (FUN_14072c9b0) caller of 0x72ED70

/* WARNING: Globals starting with '_' overlap smaller symbols at the same address */

void FUN_14072c9b0(longlong param_1)

{
  undefined1 uVar1;
  undefined1 uVar2;
  longlong *plVar3;
  longlong *plVar4;
  char cVar5;
  int iVar6;
  undefined4 uVar7;
  undefined4 uVar8;
  uint *puVar9;
  longlong lVar10;
  undefined8 uVar11;
  undefined8 *puVar12;
  ulonglong *puVar13;
  longlong lVar14;
  longlong *plVar15;
  int iVar16;
  undefined1 uVar17;
  longlong lVar18;
  int iVar19;
  uint uVar20;
  undefined1 auStackX_8 [8];
  undefined4 auStackX_10 [2];
  int aiStackX_18 [2];
  longlong lStackX_20;
  longlong in_stack_fffffffffffffe58;
  longlong lStack_180;
  longlong *plStack_178;
  undefined8 *puStack_170;
  undefined8 uStack_168;
  longlong *plStack_160;
  undefined8 *puStack_158;
  undefined8 uStack_150;
  undefined4 uStack_148;
  undefined1 auStack_144 [4];
  longlong lStack_140;
  longlong lStack_138;
  longlong lStack_130;
  longlong lStack_128;
  undefined1 auStack_120 [8];
  longlong alStack_118 [2];
  ulonglong uStack_108;
  undefined4 auStack_f8 [2];
  undefined8 uStack_f0;
  int aiStack_e8 [2];
  undefined8 uStack_e0;
  undefined8 uStack_d8;
  longlong lStack_d0;
  int aiStack_c8 [2];
  longlong lStack_c0;
  undefined8 uStack_b8;
  longlong lStack_b0;
  undefined1 auStack_a8 [8];
  undefined1 auStack_a0 [16];
  undefined1 auStack_90 [16];
  undefined1 auStack_80 [16];
  undefined1 auStack_70 [16];
  undefined1 auStack_60 [32];
  
  uStack_b8 = 0xfffffffffffffffe;
  lVar10 = *(longlong *)(param_1 + 8);
  if (*(char *)(lVar10 + 0xb8) == '\0') {
    *(undefined1 *)(param_1 + 0x1c) = 1;
  }
  else {
    lVar18 = *(longlong *)(lVar10 + 0x48);
    if (*(longlong *)(lVar10 + 0x68) == 0) {
      lStack_140 = 0;
    }
    else {
      lStack_140 = *(longlong *)(*(longlong *)(lVar10 + 0x68) + 0x90);
    }
    if (lVar18 != 0) {
      lStack_128 = lVar18;
      puVar9 = (uint *)func_0x0001401b9390(lVar10,auStackX_8);
      if ((*puVar9 >> 0x18) - 0x32 < 0x27) {
        uVar20 = *puVar9 & 0xf;
      }
      else {
        uVar20 = 0;
      }
      auStackX_8[0] = FUN_140e4eea0(*(undefined4 *)(*(longlong *)(lVar10 + 0x18) + 0xc),0);
      cVar5 = func_0x00014067a380();
      if (cVar5 == '\0') {
        if ((uVar20 == 0) &&
           ((*(char *)(*(longlong *)(param_1 + 8) + 0x40) == '\0' ||
            (*(char *)(*(longlong *)(param_1 + 8) + 0x41) == '\0')))) {
          FUN_14072ed70(param_1);
        }
        iVar6 = func_0x000140cf8b70(lVar18,0);
        uVar7 = (undefined4)((ulonglong)in_stack_fffffffffffffe58 >> 0x20);
        if (iVar6 != 0) {
          lVar18 = (longlong)iVar6 * 0x2b0;
          lStack_130 = (longlong)iVar6;
          lVar10 = (**(code **)(*_DAT_143d8e380 + 0x50))(_DAT_143d8e380,lVar18,8);
          uVar7 = (undefined4)((ulonglong)in_stack_fffffffffffffe58 >> 0x20);
          *(longlong *)(param_1 + 0xf0) = lVar10;
          if (lVar10 != 0) {
            *(int *)(param_1 + 0xe8) = iVar6;
            FUN_142520290(lVar10,0,lVar18);
            FUN_140729070(&plStack_160);
            FUN_140729070(&plStack_178);
            func_0x0001406627f0(*(undefined8 *)(param_1 + 8));
            uVar1 = auStackX_8[0];
            auStackX_10[0] = *(undefined4 *)(*(longlong *)(param_1 + 8) + 0x30);
            uStack_148 = *(undefined4 *)(*(longlong *)(param_1 + 8) + 0x34);
            iVar19 = 0;
            if (0 < iVar6) {
              lStack_138 = 0;
              uVar17 = auStackX_8[0];
              do {
                lVar10 = lStack_138;
                uVar7 = *(undefined4 *)(*(longlong *)(param_1 + 8) + 0x30);
                uVar11 = func_0x0001405451b0(param_1,auStack_144);
                func_0x00014062fb90(auStack_120,uVar7,uVar11,iVar19);
                uVar7 = auStackX_10[0];
                lVar18 = (longlong)iVar19 * 0x2b0;
                lStack_180 = *(longlong *)(param_1 + 0xf0) + lVar18;
                lStack_b0 = lStack_180;
                if (lStack_180 != 0) {
                  in_stack_fffffffffffffe58 =
                       CONCAT44((int)((ulonglong)in_stack_fffffffffffffe58 >> 0x20),auStackX_10[0]);
                  FUN_14071b210(lStack_180,auStack_120,param_1,iVar19,in_stack_fffffffffffffe58,
                                &uStack_148,auStackX_8[0],0);
                }
                lStack_180 = *(longlong *)(param_1 + 0xf0) + lVar10;
                FUN_14071aa70(*(longlong *)(param_1 + 0xf0) + 0x18 + lVar18,&lStackX_20);
                if ((int)lStackX_20 != 0) {
                  puVar12 = (undefined8 *)
                            func_0x00014062fb90(auStack_a8,uVar7,param_1 + 0x18,iVar19);
                  uStack_f0 = *puVar12;
                  auStack_f8[0] = (int)lStackX_20;
                  in_stack_fffffffffffffe58 =
                       CONCAT71((int7)((ulonglong)in_stack_fffffffffffffe58 >> 8),uVar17);
                  FUN_140728f30(&plStack_160,auStack_90,0,auStack_f8,in_stack_fffffffffffffe58);
                }
                iVar6 = func_0x00014071ab00(*(longlong *)(param_1 + 0xf0) + 0x18 + lVar18);
                uVar7 = auStackX_10[0];
                iVar16 = 0;
                if (0 < iVar6) {
                  do {
                    FUN_14071aae0(*(longlong *)(param_1 + 0xf0) + 0x18 + lVar18,aiStackX_18,iVar16);
                    if (aiStackX_18[0] != 0) {
                      puVar12 = (undefined8 *)
                                func_0x00014062fb90(alStack_118,uVar7,param_1 + 0x18,iVar19);
                      uStack_e0 = *puVar12;
                      aiStack_e8[0] = aiStackX_18[0];
                      in_stack_fffffffffffffe58 =
                           CONCAT71((int7)((ulonglong)in_stack_fffffffffffffe58 >> 8),uVar1);
                      FUN_140728f30(&plStack_178,auStack_80,0,aiStack_e8,in_stack_fffffffffffffe58);
                      if (_DAT_143d6f088 != 0) {
                        func_0x0001405b3d30(_DAT_143d6f088,aiStackX_18,
                                            *(longlong *)(param_1 + 0xf0) + lVar18);
                      }
                    }
                    iVar16 = iVar16 + 1;
                  } while (iVar16 < iVar6);
                  uVar17 = auStackX_8[0];
                }
                lVar18 = lStack_140;
                lVar10 = lStack_180;
                if ((lStack_140 != 0) &&
                   (iVar6 = func_0x000140cf0a50(lStack_180 + 0x20), iVar6 != -1)) {
                  uVar7 = func_0x000140cf0a50(lVar10 + 0x20);
                  puVar13 = (ulonglong *)func_0x00014071dfa0(lVar10 + 0x18,auStack_a0);
                  uStack_108 = *puVar13;
                  uVar11 = func_0x000140d5e110(0,uStack_108 >> 0x20,uVar7);
                  lVar14 = func_0x000140d5e230(lVar18,uVar11);
                  if (lVar14 == 0) {
                    cVar5 = func_0x000140d5e0c0(lVar18,uVar11);
                    if (cVar5 != '\0') {
                      lStack_d0 = lVar10;
                      uStack_d8 = uVar11;
                      in_stack_fffffffffffffe58 = FUN_140728270(param_1 + 0x1c0,&uStack_d8);
                      FUN_140728dc0(param_1 + 0x1c0,auStack_70,0,in_stack_fffffffffffffe58 + 0x20,
                                    in_stack_fffffffffffffe58);
                    }
                  }
                  else {
                    *(longlong *)(lVar10 + 0x230) = lVar14;
                    lStack_180 = lVar10;
                    FUN_1407319b0(param_1 + 0x1a0,&lStack_180);
                  }
                }
                if (*(int *)(lVar10 + 400) != -1) {
                  lStack_c0 = lVar10;
                  aiStack_c8[0] = *(int *)(lVar10 + 400);
                  in_stack_fffffffffffffe58 = FUN_140728210(param_1 + 0x1d8,aiStack_c8);
                  FUN_140728d20(param_1 + 0x1d8,auStack_60,0,in_stack_fffffffffffffe58 + 0x20,
                                in_stack_fffffffffffffe58);
                }
                iVar19 = iVar19 + 1;
                lStack_138 = lStack_138 + 0x2b0;
                lStack_130 = lStack_130 + -1;
              } while (lStack_130 != 0);
              lStack_130 = 0;
            }
            if ((int)uStack_150 != 0) {
              lVar18 = (longlong)(int)uStack_150;
              lVar10 = (**(code **)(*_DAT_143d8e380 + 0x50))(_DAT_143d8e380,lVar18 << 4,8);
              *(longlong *)(param_1 + 0x188) = lVar10;
              if (lVar10 != 0) {
                *(int *)(param_1 + 0x184) = (int)uStack_150;
                FUN_142520290(lVar10,0,lVar18 << 4);
                plVar15 = (longlong *)*puStack_158;
                if (0 < (int)uStack_150) {
                  lVar10 = 0;
                  do {
                    lVar14 = *(longlong *)(param_1 + 0x188);
                    *(int *)(lVar14 + lVar10) = (int)plVar15[4];
                    *(longlong *)(lVar14 + 8 + lVar10) = plVar15[5];
                    lVar10 = lVar10 + 0x10;
                    if (*(char *)((longlong)plVar15 + 0x19) == '\0') {
                      plVar3 = (longlong *)plVar15[2];
                      if (*(char *)((longlong)plVar3 + 0x19) == '\0') {
                        cVar5 = *(char *)(*plVar3 + 0x19);
                        plVar15 = plVar3;
                        plVar3 = (longlong *)*plVar3;
                        while (cVar5 == '\0') {
                          cVar5 = *(char *)(*plVar3 + 0x19);
                          plVar15 = plVar3;
                          plVar3 = (longlong *)*plVar3;
                        }
                      }
                      else {
                        cVar5 = *(char *)(plVar15[1] + 0x19);
                        plVar4 = (longlong *)plVar15[1];
                        plVar3 = plVar15;
                        while ((plVar15 = plVar4, cVar5 == '\0' &&
                               (plVar3 == (longlong *)plVar15[2]))) {
                          cVar5 = *(char *)(plVar15[1] + 0x19);
                          plVar4 = (longlong *)plVar15[1];
                          plVar3 = plVar15;
                        }
                      }
                    }
                    lVar18 = lVar18 + -1;
                  } while (lVar18 != 0);
                }
              }
            }
            if ((int)uStack_168 != 0) {
              lVar18 = (longlong)(int)uStack_168;
              lVar10 = (**(code **)(*_DAT_143d8e380 + 0x50))(_DAT_143d8e380,lVar18 << 4,8);
              *(longlong *)(param_1 + 0x198) = lVar10;
              if (lVar10 != 0) {
                *(int *)(param_1 + 400) = (int)uStack_168;
                FUN_142520290(lVar10,0,lVar18 << 4);
                plVar15 = (longlong *)*puStack_170;
                if (0 < (int)uStack_168) {
                  lVar10 = 0;
                  do {
                    lVar14 = *(longlong *)(param_1 + 0x198);
                    *(int *)(lVar14 + lVar10) = (int)plVar15[4];
                    *(longlong *)(lVar14 + 8 + lVar10) = plVar15[5];
                    lVar10 = lVar10 + 0x10;
                    if (*(char *)((longlong)plVar15 + 0x19) == '\0') {
                      plVar3 = (longlong *)plVar15[2];
                      if (*(char *)((longlong)plVar3 + 0x19) == '\0') {
                        cVar5 = *(char *)(*plVar3 + 0x19);
                        plVar15 = plVar3;
                        plVar3 = (longlong *)*plVar3;
                        while (cVar5 == '\0') {
                          cVar5 = *(char *)(*plVar3 + 0x19);
                          plVar15 = plVar3;
                          plVar3 = (longlong *)*plVar3;
                        }
                      }
                      else {
                        cVar5 = *(char *)(plVar15[1] + 0x19);
                        plVar4 = (longlong *)plVar15[1];
                        plVar3 = plVar15;
                        while ((plVar15 = plVar4, cVar5 == '\0' &&
                               (plVar3 == (longlong *)plVar15[2]))) {
                          cVar5 = *(char *)(plVar15[1] + 0x19);
                          plVar4 = (longlong *)plVar15[1];
                          plVar3 = plVar15;
                        }
                      }
                    }
                    lVar18 = lVar18 + -1;
                  } while (lVar18 != 0);
                }
              }
            }
            *(undefined4 *)(param_1 + 0x140) = *(undefined4 *)(param_1 + 0xe8);
            cVar5 = *(char *)((longlong)puStack_170[1] + 0x19);
            plVar15 = (longlong *)puStack_170[1];
            while (cVar5 == '\0') {
              FUN_14072e300(&plStack_178,plVar15[2]);
              plVar3 = (longlong *)*plVar15;
              (**(code **)(*plStack_178 + 0x68))(plStack_178,plVar15);
              plVar15 = plVar3;
              cVar5 = *(char *)((longlong)plVar3 + 0x19);
            }
            puStack_170[1] = puStack_170;
            *puStack_170 = puStack_170;
            puStack_170[2] = puStack_170;
            uStack_168 = 0;
            (**(code **)(*plStack_178 + 0x68))(plStack_178,puStack_170);
            cVar5 = *(char *)((longlong)puStack_158[1] + 0x19);
            plVar15 = (longlong *)puStack_158[1];
            while (uVar7 = (undefined4)((ulonglong)in_stack_fffffffffffffe58 >> 0x20), cVar5 == '\0'
                  ) {
              FUN_14072e300(&plStack_160,plVar15[2]);
              plVar3 = (longlong *)*plVar15;
              (**(code **)(*plStack_160 + 0x68))(plStack_160,plVar15);
              plVar15 = plVar3;
              cVar5 = *(char *)((longlong)plVar3 + 0x19);
            }
            puStack_158[1] = puStack_158;
            *puStack_158 = puStack_158;
            puStack_158[2] = puStack_158;
            uStack_150 = 0;
            (**(code **)(*plStack_160 + 0x68))(plStack_160,puStack_158);
          }
          lVar18 = lStack_128;
        }
        iVar6 = 0;
        FUN_14072eee0(param_1);
        if ((uVar20 == 0) &&
           ((*(char *)(*(longlong *)(param_1 + 8) + 0x40) == '\0' ||
            (*(char *)(*(longlong *)(param_1 + 8) + 0x41) == '\0')))) {
          FUN_14072f590(param_1);
        }
        FUN_14072edb0(param_1,lVar18);
        if ((*(longlong *)(*(longlong *)(param_1 + 8) + 0x28) == 0) &&
           (lVar10 = *(longlong *)(*(longlong *)(param_1 + 8) + 0x50), lVar10 != 0)) {
          func_0x0001406627f0();
          uVar11 = func_0x000140329940(lVar10,auStackX_8);
          FUN_1401b76e0(uVar11,auStackX_10);
          iVar19 = func_0x000140cf8b70(lVar10,0);
          if (0 < iVar19) {
            lVar10 = (**(code **)(*_DAT_143d8e380 + 0x50))
                               (_DAT_143d8e380,(longlong)iVar19 * 0x2b0,8);
            *(longlong *)(param_1 + 0x100) = lVar10;
            if (lVar10 != 0) {
              *(int *)(param_1 + 0xf8) = iVar19;
              FUN_142520290(lVar10,0,(longlong)iVar19 * 0x2b0);
              lVar10 = func_0x0001405451b0(param_1,aiStackX_18);
              uVar1 = *(undefined1 *)(lVar10 + 1);
              lVar10 = func_0x0001405451b0(param_1,&lStackX_20);
              uVar17 = *(undefined1 *)(lVar10 + 2);
              lVar10 = func_0x0001405451b0(param_1,auStack_144);
              uVar2 = *(undefined1 *)(lVar10 + 3);
              uVar8 = FUN_140721520();
              FUN_140662020(auStackX_8,uVar2,uVar17,uVar1,CONCAT44(uVar7,uVar8));
              if (0 < iVar19) {
                lVar10 = 0;
                do {
                  lVar18 = *(longlong *)(param_1 + 0x100) + lVar10;
                  lStackX_20 = lVar18;
                  func_0x00014062fb90(aiStackX_18,*(undefined4 *)(*(longlong *)(param_1 + 8) + 0x30)
                                      ,auStackX_8,iVar6);
                  alStack_118[0] = lVar18;
                  if (lVar18 != 0) {
                    FUN_14071b210(lVar18,aiStackX_18,param_1,iVar6,0xffffffff,auStackX_10,0,1);
                  }
                  iVar6 = iVar6 + 1;
                  lVar10 = lVar10 + 0x2b0;
                } while (iVar6 < iVar19);
              }
              *(int *)(param_1 + 0x140) = *(int *)(param_1 + 0x140) + *(int *)(param_1 + 0xf8);
            }
          }
        }
        FUN_14072df30(param_1);
      }
    }
    *(undefined1 *)(param_1 + 0x1c) = 1;
  }
  return;
}


