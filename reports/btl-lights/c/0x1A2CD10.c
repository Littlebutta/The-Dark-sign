// 0x1A2CD10 (FUN_141a2cd10) callee

void FUN_141a2cd10(longlong param_1,undefined8 *param_2)

{
  undefined8 *puVar1;
  longlong lVar2;
  longlong lVar3;
  
  puVar1 = *(undefined8 **)(param_1 + 0x10);
  if ((param_2 < puVar1) && (*(undefined8 **)(param_1 + 8) <= param_2)) {
    lVar3 = (longlong)param_2 - (longlong)*(undefined8 **)(param_1 + 8) >> 3;
    if (puVar1 == *(undefined8 **)(param_1 + 0x18)) {
      FUN_141a2cae0(param_1,1);
    }
    if (*(undefined8 **)(param_1 + 0x10) != (undefined8 *)0x0) {
      lVar2 = *(longlong *)(param_1 + 8);
      **(undefined8 **)(param_1 + 0x10) = *(undefined8 *)(lVar2 + lVar3 * 8);
      *(undefined8 *)(lVar2 + lVar3 * 8) = 0;
      *(longlong *)(param_1 + 0x10) = *(longlong *)(param_1 + 0x10) + 8;
      return;
    }
  }
  else {
    if (puVar1 == *(undefined8 **)(param_1 + 0x18)) {
      FUN_141a2cae0(param_1,1);
    }
    if (*(undefined8 **)(param_1 + 0x10) != (undefined8 *)0x0) {
      **(undefined8 **)(param_1 + 0x10) = *param_2;
      *param_2 = 0;
    }
  }
  *(longlong *)(param_1 + 0x10) = *(longlong *)(param_1 + 0x10) + 8;
  return;
}


