// 0x1CCD410 FUN_141ccd410

/* WARNING: Globals starting with '_' overlap smaller symbols at the same address */

void FUN_141ccd410(longlong param_1,float param_2)

{
  undefined8 *puVar1;
  undefined8 *puVar2;
  undefined8 uVar3;
  undefined8 uVar4;
  undefined8 uVar5;
  undefined8 uVar6;
  int iVar7;
  float *pfVar8;
  float *pfVar9;
  float fVar10;
  
  pfVar8 = *(float **)(param_1 + 0x10);
  if (pfVar8 != *(float **)(param_1 + 0x18)) {
    pfVar9 = pfVar8 + 6;
    do {
      puVar1 = *(undefined8 **)(pfVar9 + 4);
      puVar2 = *(undefined8 **)(pfVar9 + 6);
      if (0.0 < pfVar9[3]) {
        fVar10 = pfVar9[3] / pfVar9[2];
        uVar3 = CONCAT44(fVar10 * pfVar9[-5],fVar10 * *pfVar8);
        uVar4 = CONCAT44(fVar10 * pfVar9[-3],fVar10 * pfVar9[-4]);
        uVar5 = CONCAT44(fVar10 * pfVar9[-1],fVar10 * pfVar9[-2]);
        uVar6 = CONCAT44(fVar10 * pfVar9[1],fVar10 * *pfVar9);
        if ((puVar1 != (undefined8 *)0x0) && (*(char *)((longlong)puVar1 + 0x10d) == '\0')) {
          puVar1[0xe] = uVar3;
          puVar1[0xf] = uVar4;
          puVar1[0x10] = uVar5;
          puVar1[0x11] = uVar6;
        }
        if ((puVar2 != (undefined8 *)0x0) && (*(char *)((longlong)puVar2 + 0x10d) == '\0')) {
          puVar2[0xe] = uVar3;
          puVar2[0xf] = uVar4;
          puVar2[0x10] = uVar5;
          puVar2[0x11] = uVar6;
        }
        pfVar8 = pfVar8 + 0x10;
        pfVar9[3] = pfVar9[3] - param_2;
        pfVar9 = pfVar9 + 0x10;
      }
      else {
        if (puVar1 != (undefined8 *)0x0) {
          FUN_141a2c4a0(*(undefined8 *)(_DAT_1447f67c8 + 0xc518),puVar1,0);
          iVar7 = FUN_141ebd760(puVar1 + 1);
          if (iVar7 == 1) {
            (**(code **)*puVar1)(puVar1);
          }
          else if (iVar7 < 1) {
            FUN_141ebcd00(0,0xab,&UNK_143299510);
          }
        }
        if (puVar2 != (undefined8 *)0x0) {
          FUN_141a2c4a0(*(undefined8 *)(_DAT_1447f67c8 + 0xc518),puVar2,0);
          iVar7 = FUN_141ebd760(puVar2 + 1);
          if (iVar7 == 1) {
            (**(code **)*puVar2)(puVar2);
          }
          else if (iVar7 < 1) {
            FUN_141ebcd00(0,0xab,&UNK_143299510);
          }
        }
        FUN_14251fe40(pfVar8,pfVar9 + 10,*(longlong *)(param_1 + 0x18) - (longlong)(pfVar9 + 10));
        *(longlong *)(param_1 + 0x18) = *(longlong *)(param_1 + 0x18) + -0x40;
      }
    } while (pfVar8 != *(float **)(param_1 + 0x18));
  }
  if (DAT_1447fd35b != '\0') {
    _DAT_1447fd390 =
         (undefined4)(*(longlong *)(param_1 + 0x18) - *(longlong *)(param_1 + 0x10) >> 6);
  }
  return;
}


