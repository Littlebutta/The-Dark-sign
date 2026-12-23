// 0x67A380 (FUN_14067a380) callee

/* WARNING: Globals starting with '_' overlap smaller symbols at the same address */

longlong FUN_14067a380(void)

{
  uint7 uVar1;
  
  uVar1 = (uint7)((ulonglong)_DAT_143d709a8 >> 8);
  if ((*(char *)(_DAT_143d709a8 + 0xdae) == '\0') && (*(char *)(_DAT_143d709a8 + 0xdb4) == '\0')) {
    return (ulonglong)uVar1 << 8;
  }
  return CONCAT71(uVar1,1);
}


