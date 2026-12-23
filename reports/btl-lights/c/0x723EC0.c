// 0x723EC0 (FUN_140723ec0) caller of 0x72C9B0

/* WARNING: Globals starting with '_' overlap smaller symbols at the same address */

ulonglong FUN_140723ec0(longlong param_1,uint *param_2,longlong param_3)

{
  undefined8 *puVar1;
  longlong lVar2;
  undefined8 uVar3;
  undefined4 uVar4;
  undefined4 uVar5;
  undefined4 uVar6;
  int iVar7;
  undefined8 *puVar8;
  undefined8 *puVar9;
  undefined8 *puVar10;
  undefined1 auStack_28 [32];
  
  puVar1 = *(undefined8 **)(param_1 + 0x28);
  puVar9 = (undefined8 *)puVar1[1];
  puVar10 = puVar1;
  if (*(char *)((longlong)puVar9 + 0x19) == '\0') {
    puVar8 = puVar9;
    do {
      if (*(uint *)(puVar8 + 4) < *param_2) {
        puVar9 = (undefined8 *)puVar8[2];
      }
      else {
        puVar9 = (undefined8 *)*puVar8;
        puVar10 = puVar8;
      }
      puVar8 = puVar9;
    } while (*(char *)((longlong)puVar9 + 0x19) == '\0');
  }
  if ((puVar10 == puVar1) ||
     (puVar9 = (undefined8 *)(ulonglong)*(uint *)(puVar10 + 4), *param_2 < *(uint *)(puVar10 + 4)))
  {
    puVar10 = puVar1;
  }
  if (puVar10 == puVar1) {
    return (ulonglong)puVar9 & 0xffffffffffffff00;
  }
  lVar2 = puVar10[5];
  FUN_14072c9b0(lVar2);
  uVar6 = uRam0000000143d6eac4;
  uVar5 = uRam0000000143d6eac0;
  uVar4 = uRam0000000143d6eabc;
  *(undefined4 *)(lVar2 + 0x28) = _DAT_143d6eab8;
  *(undefined4 *)(lVar2 + 0x2c) = uVar4;
  *(undefined4 *)(lVar2 + 0x30) = uVar5;
  *(undefined4 *)(lVar2 + 0x34) = uVar6;
  uVar6 = uRam0000000143d6ead4;
  uVar5 = uRam0000000143d6ead0;
  uVar4 = uRam0000000143d6eacc;
  *(undefined4 *)(lVar2 + 0x38) = _DAT_143d6eac8;
  *(undefined4 *)(lVar2 + 0x3c) = uVar4;
  *(undefined4 *)(lVar2 + 0x40) = uVar5;
  *(undefined4 *)(lVar2 + 0x44) = uVar6;
  iVar7 = FUN_1407244f0(param_1,param_3 + 0x34);
  uVar3 = CONCAT44(uRam0000000143d6eac4,uRam0000000143d6eac0);
  if (iVar7 == 0) {
    *(ulonglong *)(lVar2 + 0x68) = CONCAT44(uRam0000000143d6eabc,_DAT_143d6eab8);
    *(undefined8 *)(lVar2 + 0x70) = uVar3;
    uVar3 = CONCAT44(uRam0000000143d6ead4,uRam0000000143d6ead0);
    *(ulonglong *)(lVar2 + 0x78) = CONCAT44(uRam0000000143d6eacc,_DAT_143d6eac8);
    *(undefined8 *)(lVar2 + 0x80) = uVar3;
  }
  else {
    *(ulonglong *)(lVar2 + 0x28) = CONCAT44(uRam0000000143d6eabc,_DAT_143d6eab8);
    *(undefined8 *)(lVar2 + 0x30) = uVar3;
    uVar3 = CONCAT44(uRam0000000143d6ead4,uRam0000000143d6ead0);
    *(ulonglong *)(lVar2 + 0x38) = CONCAT44(uRam0000000143d6eacc,_DAT_143d6eac8);
    *(undefined8 *)(lVar2 + 0x40) = uVar3;
  }
  uVar3 = CONCAT44(uRam0000000143d6eac4,uRam0000000143d6eac0);
  *(ulonglong *)(lVar2 + 0xa8) = CONCAT44(uRam0000000143d6eabc,_DAT_143d6eab8);
  *(undefined8 *)(lVar2 + 0xb0) = uVar3;
  uVar3 = CONCAT44(uRam0000000143d6ead4,uRam0000000143d6ead0);
  *(ulonglong *)(lVar2 + 0xb8) = CONCAT44(uRam0000000143d6eacc,_DAT_143d6eac8);
  *(undefined8 *)(lVar2 + 0xc0) = uVar3;
  return CONCAT71((int7)((ulonglong)auStack_28 >> 8),1);
}


