// 0x7334B0 (FUN_1407334b0) caller of 0x72C9B0

void FUN_1407334b0(longlong param_1,longlong param_2)

{
  longlong *plVar1;
  longlong lVar2;
  int iVar3;
  longlong *plVar4;
  uint auStackX_10 [6];
  uint auStack_18 [2];
  longlong lStack_10;
  
  if (*(longlong *)(param_2 + 0x28) == 0) {
    iVar3 = *(int *)(param_2 + 0x30);
  }
  else {
    iVar3 = -1;
  }
  auStackX_10[0] = *(uint *)(param_2 + 0x34);
  if (iVar3 < 0) {
    lVar2 = 0;
    if ((longlong)*(int *)(param_1 + 0x50) < 1) {
      return;
    }
    plVar4 = (longlong *)(param_1 + 0x58);
    while (plVar1 = (longlong *)*plVar4, *(uint *)(plVar1[1] + 0xc) != auStackX_10[0] >> 0x18) {
      lVar2 = lVar2 + 1;
      plVar4 = plVar4 + 1;
      if (*(int *)(param_1 + 0x50) <= lVar2) {
        return;
      }
    }
    (**(code **)(*plVar1 + 0x88))(plVar1,auStackX_10,param_2);
    lStack_10 = (**(code **)(*plVar1 + 0x78))(plVar1,auStackX_10);
    if (lStack_10 == 0) {
      return;
    }
  }
  else {
    FUN_14072c9b0(*(longlong *)(param_1 + 0x30) + (longlong)iVar3 * 0x220);
    lStack_10 = *(longlong *)(param_1 + 0x30) + (longlong)iVar3 * 0x220;
  }
  auStack_18[0] = auStackX_10[0];
  lVar2 = FUN_140731bd0(param_1 + 0x19f50,auStack_18);
  FUN_140722ce0(param_1 + 0x19f50,auStack_18,0,lVar2 + 0x20,lVar2);
  return;
}


