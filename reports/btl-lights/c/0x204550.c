// 0x204550 (FUN_140204550) caller of 0x19F8E20

/* WARNING: Globals starting with '_' overlap smaller symbols at the same address */

void FUN_140204550(longlong param_1,undefined8 param_2,undefined8 param_3,undefined8 param_4)

{
  longlong *plVar1;
  longlong *plVar2;
  longlong lVar3;
  undefined8 uVar4;
  longlong lVar5;
  undefined8 unaff_RBX;
  
  lVar3 = FUN_14265d170();
  uVar4 = func_0x00014265d1d0(param_1);
  if (lVar3 != 0) {
    lVar5 = (**(code **)(*_DAT_143d8e390 + 0x48))(_DAT_143d8e390,uVar4);
    *(longlong *)(param_1 + 0x90) = lVar5;
    if (lVar5 != 0) {
      FUN_14251fe40(lVar5,lVar3,uVar4);
      *(undefined8 *)(param_1 + 0x98) = uVar4;
      uVar4 = FUN_1419f8e20(lVar5);
      *(undefined8 *)(param_1 + 0xa0) = uVar4;
    }
  }
  if ((*(longlong *)(param_1 + 0x78) != 0) &&
     (plVar2 = *(longlong **)(*(longlong *)(param_1 + 0x78) + 0x20), plVar2 != (longlong *)0x0)) {
    if ((int)plVar2[6] == 0) {
      FUN_141ebcd00(&UNK_143280d08,0xc9,&UNK_14327ec72,param_4,unaff_RBX);
    }
    plVar1 = plVar2 + 6;
    *(int *)plVar1 = (int)*plVar1 + -1;
    if ((int)*plVar1 == 0) {
      plVar2[4] = 0;
      plVar2[5] = 0;
                    /* WARNING: Could not recover jumptable at 0x00014265d251. Too many branches */
                    /* WARNING: Treating indirect jump as call */
      (**(code **)(*plVar2 + 0x20))(plVar2);
      return;
    }
  }
  return;
}


