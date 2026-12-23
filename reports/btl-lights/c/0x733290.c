// 0x733290 (FUN_140733290) caller of 0x72C9B0

/* WARNING: Globals starting with '_' overlap smaller symbols at the same address */

void FUN_140733290(longlong param_1,longlong param_2)

{
  longlong lVar1;
  undefined4 uVar2;
  undefined8 uVar3;
  undefined8 uVar4;
  char cVar5;
  longlong lVar6;
  undefined8 uVar7;
  longlong lVar8;
  longlong *plVar9;
  int iVar10;
  undefined4 uStack_50;
  undefined4 uStack_4c;
  undefined8 uStack_48;
  undefined8 uStack_40;
  undefined8 uStack_38;
  
  if ((*(longlong *)(param_1 + 0x38) == 0) && (lVar8 = *(longlong *)(param_2 + 0x80), lVar8 != 0)) {
    uVar7 = 0;
    iVar10 = 0;
    if (0 < *(int *)(param_1 + 0x50)) {
      plVar9 = (longlong *)(param_1 + 0x58);
      do {
        lVar1 = *plVar9;
        if (*(int *)(*(longlong *)(lVar1 + 8) + 0xc) == *(int *)(param_2 + 0xc)) {
          lVar6 = func_0x000141ebd430(0x220,8);
          if (lVar6 != 0) {
            uVar7 = FUN_1407292b0(lVar6,lVar8,lVar1);
          }
          *(undefined8 *)(param_1 + 0x38) = uVar7;
          func_0x00014072c210(uVar7);
          uVar2 = _DAT_1432a3bb0;
          do {
            cVar5 = func_0x00014072dc40(*(undefined8 *)(param_1 + 0x38),uVar2);
          } while (cVar5 == '\0');
          FUN_14072c9b0(*(undefined8 *)(param_1 + 0x38));
          uVar4 = uRam0000000143d6ead0;
          uVar3 = _DAT_143d6eac8;
          uVar7 = uRam0000000143d6eac0;
          lVar1 = *(longlong *)(param_1 + 0x38);
          *(undefined8 *)(lVar1 + 0x28) = _DAT_143d6eab8;
          *(undefined8 *)(lVar1 + 0x30) = uVar7;
          *(undefined8 *)(lVar1 + 0x38) = uVar3;
          *(undefined8 *)(lVar1 + 0x40) = uVar4;
          uVar7 = uRam0000000143d6eac0;
          lVar1 = *(longlong *)(param_1 + 0x38);
          *(undefined8 *)(lVar1 + 0x68) = _DAT_143d6eab8;
          *(undefined8 *)(lVar1 + 0x70) = uVar7;
          uVar7 = uRam0000000143d6ead0;
          *(undefined8 *)(lVar1 + 0x78) = _DAT_143d6eac8;
          *(undefined8 *)(lVar1 + 0x80) = uVar7;
          uVar3 = uRam0000000143d6ead0;
          uVar7 = _DAT_143d6eac8;
          uStack_40 = _DAT_143d6eac8;
          uStack_38 = uRam0000000143d6ead0;
          lVar1 = *(longlong *)(param_1 + 0x38);
          uStack_50 = (undefined4)_DAT_143d6eab8;
          uStack_4c = (undefined4)((ulonglong)_DAT_143d6eab8 >> 0x20);
          uStack_48._0_4_ = (undefined4)uRam0000000143d6eac0;
          uStack_48._4_4_ = (undefined4)((ulonglong)uRam0000000143d6eac0 >> 0x20);
          *(undefined4 *)(lVar1 + 0xa8) = uStack_50;
          *(undefined4 *)(lVar1 + 0xac) = uStack_4c;
          *(undefined4 *)(lVar1 + 0xb0) = (undefined4)uStack_48;
          *(undefined4 *)(lVar1 + 0xb4) = uStack_48._4_4_;
          uStack_40._0_4_ = (undefined4)uVar7;
          uStack_40._4_4_ = (undefined4)((ulonglong)uVar7 >> 0x20);
          uStack_38._0_4_ = (undefined4)uVar3;
          uStack_38._4_4_ = (undefined4)((ulonglong)uVar3 >> 0x20);
          *(undefined4 *)(lVar1 + 0xb8) = (undefined4)uStack_40;
          *(undefined4 *)(lVar1 + 0xbc) = uStack_40._4_4_;
          *(undefined4 *)(lVar1 + 0xc0) = (undefined4)uStack_38;
          *(undefined4 *)(lVar1 + 0xc4) = uStack_38._4_4_;
          _uStack_50 = CONCAT44(uStack_4c,*(undefined4 *)(lVar8 + 0x34));
          uStack_48 = *(undefined8 *)(param_1 + 0x38);
          uStack_40 = uVar7;
          uStack_38 = uVar3;
          lVar8 = FUN_140731bd0(param_1 + 0x19f50,&uStack_50);
          FUN_140722ce0(param_1 + 0x19f50,&uStack_50,0,lVar8 + 0x20,lVar8);
          return;
        }
        iVar10 = iVar10 + 1;
        plVar9 = plVar9 + 1;
      } while (iVar10 < *(int *)(param_1 + 0x50));
    }
  }
  return;
}


