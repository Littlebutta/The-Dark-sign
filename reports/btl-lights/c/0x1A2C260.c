// 0x1A2C260 (FUN_141a2c260) caller of 0x1A29480

undefined8 *
FUN_141a2c260(longlong param_1,undefined1 *param_2,undefined1 param_3,undefined4 param_4)

{
  int iVar1;
  longlong lVar2;
  undefined8 *puVar3;
  
  lVar2 = func_0x000141ebd430(0x370,0x10,*(undefined8 *)(param_1 + 0x10));
  if (lVar2 == 0) {
    puVar3 = (undefined8 *)0x0;
  }
  else {
    puVar3 = (undefined8 *)FUN_141a46d90(lVar2);
  }
  if (puVar3 != (undefined8 *)0x0) {
    FUN_141ebd720(puVar3 + 1);
  }
  FUN_141a476e0(puVar3,param_2 + 0x10);
  FUN_141a478b0(puVar3,*(undefined4 *)(param_2 + 0x50),*(undefined4 *)(param_2 + 0x54),
                *(undefined4 *)(param_2 + 0x58),*(undefined4 *)(param_2 + 0x5c));
  *(undefined1 *)((longlong)puVar3 + 0x10c) = *param_2;
  if (*(char *)((longlong)puVar3 + 0x10d) == '\0') {
    *(undefined1 *)((longlong)puVar3 + 0xaf) = param_2[1];
  }
  *(undefined1 *)(puVar3 + 0x1c) = param_2[2];
  *(undefined1 *)((longlong)puVar3 + 0xe1) = param_2[3];
  *(undefined4 *)((longlong)puVar3 + 0xe4) = *(undefined4 *)(param_2 + 4);
  *(undefined4 *)(puVar3 + 0x1d) = *(undefined4 *)(param_2 + 8);
  FUN_141a29480(param_1,puVar3,param_3,param_4);
  iVar1 = FUN_141ebd760(puVar3 + 1);
  if (iVar1 == 1) {
    (**(code **)*puVar3)(puVar3);
  }
  else if (iVar1 < 1) {
    FUN_141ebcd00(0,0xab,&UNK_143299510);
  }
  return puVar3;
}


