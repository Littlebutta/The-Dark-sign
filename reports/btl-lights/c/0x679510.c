// 0x679510 (FUN_140679510) callee

bool FUN_140679510(undefined8 param_1)

{
  char cVar1;
  undefined8 uVar2;
  uint auStackX_10 [2];
  undefined1 auStackX_18 [16];
  
  uVar2 = FUN_1401b76e0(param_1,auStackX_18);
  FUN_1406797b0(auStackX_10,uVar2,0);
  cVar1 = func_0x0001406622e0(auStackX_10);
  if (cVar1 == '\0') {
    return false;
  }
  return (auStackX_10[0] >> 4 & 0xf) == 1;
}


