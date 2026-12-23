// 0x1AEF5D0 (FUN_141aef5d0) callee

void FUN_141aef5d0(longlong param_1,float param_2)

{
  *(undefined4 *)(param_1 + 0xf0) = 0;
  *(float *)(param_1 + 0xec) = ABS(param_2);
  if (ABS(param_2) == 0.0) {
    *(undefined4 *)(param_1 + 0xf4) = 0x3f800000;
    return;
  }
  *(undefined4 *)(param_1 + 0xf4) = 0;
  return;
}


