using System.Text;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// A compiled Havok Script (HKS) AI file as DS3 and Elden Ring ship them in their .luabnd binders. Both games write
/// the same layout, byte for byte in the header (checked on 2026-11-12 against DS3's m39 223000_battle.lua and Elden
/// Ring's aicommon goal_list.lua), so a DS3 script loads in Elden Ring as it is; only the globals it names have to
/// exist there. Layout, learned from those files (it is the stripped FromSoftware variant of HKS, not hksc's):
/// <list type="bullet">
/// <item>header: "\x1bLua", version 0x50 and 17 more fixed bytes (the same in both games);</item>
/// <item>function: u64 name length + name (main "=(none)", nested ones empty), u32 line defined, u8, u8 parameter
/// count, u8, u8 frame size, 12 more bytes, u32 constant count + constants (u8 type: 0 nil, 1 boolean (u8),
/// 3 number (f64), 4 string (u64 length with the terminating zero, bytes)), u32 nested function count + the nested
/// functions, u32 instruction count + 32-bit instructions.</item>
/// </list>
/// The reader is only as deep as the port needs: names, string constants, and adding numeric globals to a flat list
/// of LOADK / SETGLOBAL pairs (Elden Ring's goal_list.lua is nothing else: "GOAL_X = 123000" for each goal).
/// Community reference for the format family: katalash's DSLuaDecompiler (HKS reader for DS3, Sekiro and Elden Ring).
/// </summary>
public sealed class HksChunk
{
    public const int HeaderLength = 22;
    private static readonly byte[] Magic = [0x1B, (byte)'L', (byte)'u', (byte)'a', 0x50];

    public byte[] Header = [];
    public Function Main = new();

    public sealed class Function
    {
        public string Name = "";
        public byte[] Fixed = new byte[20];
        public List<Constant> Constants = [];
        public List<Function> Functions = [];
        public List<uint> Instructions = [];

        public IEnumerable<Function> All() => new[] { this }.Concat(Functions.SelectMany(f => f.All()));
    }

    public readonly record struct Constant(byte Type, object? Value)
    {
        public static Constant Text(string s) => new(4, s);
        public static Constant Number(double d) => new(3, d);
        public string? AsString => Type == 4 ? (string?)Value : null;
        public double? AsNumber => Type == 3 ? (double?)Value : null;
    }

    public static bool Is(byte[] bytes) => bytes.Length > HeaderLength && bytes.AsSpan(0, Magic.Length).SequenceEqual(Magic);

    public static HksChunk Read(byte[] bytes)
    {
        if (!Is(bytes))
            throw new InvalidDataException("not a compiled HKS file (no \\x1bLuaP header)");
        var chunk = new HksChunk { Header = bytes[..HeaderLength] };
        int pos = HeaderLength;
        chunk.Main = ReadFunction(bytes, ref pos);
        if (pos != bytes.Length)
            throw new InvalidDataException($"HKS file has {bytes.Length - pos} bytes after the main function");
        return chunk;
    }

    private static Function ReadFunction(byte[] b, ref int pos)
    {
        var f = new Function();
        long nameLength = BitConverter.ToInt64(b, pos);
        pos += 8;
        if (nameLength < 0 || nameLength > 4096)
            throw new InvalidDataException($"HKS function name length {nameLength} at {pos - 8}");
        f.Name = nameLength == 0 ? "" : Encoding.Latin1.GetString(b, pos, (int)nameLength - 1);
        pos += (int)nameLength;
        f.Fixed = b[pos..(pos + 20)];
        pos += 20;
        int constants = Count(b, ref pos, 1_000_000, "constants");
        for (int i = 0; i < constants; i++)
        {
            byte type = b[pos++];
            switch (type)
            {
                case 0:
                    f.Constants.Add(new Constant(0, null));
                    break;
                case 1:
                    f.Constants.Add(new Constant(1, b[pos++] != 0));
                    break;
                case 3:
                    f.Constants.Add(new Constant(3, BitConverter.ToDouble(b, pos)));
                    pos += 8;
                    break;
                case 4:
                    long length = BitConverter.ToInt64(b, pos);
                    pos += 8;
                    if (length < 1 || length > 1 << 20)
                        throw new InvalidDataException($"HKS string length {length} at {pos - 8}");
                    f.Constants.Add(Constant.Text(Encoding.Latin1.GetString(b, pos, (int)length - 1)));
                    pos += (int)length;
                    break;
                default:
                    throw new InvalidDataException($"HKS constant type {type} at {pos - 1} is not read by the port");
            }
        }
        int functions = Count(b, ref pos, 100_000, "functions");
        for (int i = 0; i < functions; i++)
            f.Functions.Add(ReadFunction(b, ref pos));
        int instructions = Count(b, ref pos, 10_000_000, "instructions");
        for (int i = 0; i < instructions; i++, pos += 4)
            f.Instructions.Add(BitConverter.ToUInt32(b, pos));
        return f;
    }

    private static int Count(byte[] b, ref int pos, int max, string what)
    {
        int n = BitConverter.ToInt32(b, pos);
        pos += 4;
        if (n < 0 || n > max)
            throw new InvalidDataException($"HKS {what} count {n} at {pos - 4}");
        return n;
    }

    public byte[] Write()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(Header);
        WriteFunction(w, Main);
        return ms.ToArray();
    }

    private static void WriteFunction(BinaryWriter w, Function f)
    {
        if (f.Name.Length == 0)
            w.Write(0L);
        else
        {
            w.Write((long)f.Name.Length + 1);
            w.Write(Encoding.Latin1.GetBytes(f.Name));
            w.Write((byte)0);
        }
        w.Write(f.Fixed);
        w.Write(f.Constants.Count);
        foreach (var c in f.Constants)
        {
            w.Write(c.Type);
            switch (c.Type)
            {
                case 1: w.Write((byte)((bool)c.Value! ? 1 : 0)); break;
                case 3: w.Write((double)c.Value!); break;
                case 4:
                    var s = Encoding.Latin1.GetBytes((string)c.Value!);
                    w.Write((long)s.Length + 1);
                    w.Write(s);
                    w.Write((byte)0);
                    break;
            }
        }
        w.Write(f.Functions.Count);
        foreach (var child in f.Functions)
            WriteFunction(w, child);
        w.Write(f.Instructions.Count);
        foreach (var i in f.Instructions)
            w.Write(i);
    }

    public static int Op(uint instruction) => (int)(instruction & 0x3F);
    public static int Bx(uint instruction) => (int)((instruction >> 6) & 0x3FFFF);
    public static int A(uint instruction) => (int)(instruction >> 24);

    /// <summary>The globals the file assigns (SETGLOBAL targets in every function).</summary>
    public IEnumerable<string> AssignedGlobals() => Main.All()
        .SelectMany(f => f.Instructions.Where(i => Op(i) == 7).Select(i => Bx(i) < f.Constants.Count ? f.Constants[Bx(i)].AsString : null))
        .OfType<string>().Distinct(StringComparer.Ordinal);

    /// <summary>The globals the file reads (GETGLOBAL sources in every function).</summary>
    public IEnumerable<string> ReadGlobals() => Main.All()
        .SelectMany(f => f.Instructions.Where(i => Op(i) == 5).Select(i => Bx(i) < f.Constants.Count ? f.Constants[Bx(i)].AsString : null))
        .OfType<string>().Distinct(StringComparer.Ordinal);

    /// <summary>The globals the main chunk assigns when the file loads (functions and constants it defines).</summary>
    public IEnumerable<string> DefinedGlobals() => Main.Instructions.Where(i => Op(i) == 7)
        .Select(i => Bx(i) < Main.Constants.Count ? Main.Constants[Bx(i)].AsString : null).OfType<string>().Distinct(StringComparer.Ordinal);

    /// <summary>
    /// Points every GETGLOBAL (opcode 5) of a name in <paramref name="renames"/> at the new name, in every function: the
    /// name's constant is changed where only those reads use it, else the new name gets a constant of its own. Other
    /// uses of the string (SETGLOBAL, table keys, arguments) keep it. Returns how many reads changed.
    /// </summary>
    public int RenameGlobalReads(IReadOnlyDictionary<string, string> renames)
    {
        if (renames.Count == 0)
            return 0;
        int changed = 0;
        foreach (var f in Main.All())
        {
            for (int i = 0; i < f.Instructions.Count; i++)
            {
                uint ins = f.Instructions[i];
                if (Op(ins) != 5 || Bx(ins) >= f.Constants.Count || f.Constants[Bx(ins)].AsString is not { } name
                    || !renames.TryGetValue(name, out var to))
                    continue;
                int k = f.Constants.FindIndex(c => c.AsString == to);
                if (k < 0)
                {
                    k = f.Constants.Count;
                    f.Constants.Add(Constant.Text(to));
                }
                f.Instructions[i] = (ins & ~(0x3FFFFu << 6)) | ((uint)k << 6);
                changed++;
            }
        }
        return changed;
    }

    /// <summary>
    /// Calls <c>ai:method(X, TARGET_SELF)</c> become <c>function(ai, X)</c> for each method named (method -> function), in
    /// place, so no jump moves: SELF, GETGLOBAL X, GETGLOBAL TARGET_SELF, CALL become MOVE, GETGLOBAL function, GETGLOBAL
    /// X, CALL with one argument less. A call of any other shape stays and is counted in <paramref name="left"/>.
    /// Returns how many calls changed.
    /// </summary>
    public int ReplaceMethodCalls(IReadOnlyDictionary<string, string> methods, out int left)
    {
        int changed = 0;
        left = 0;
        foreach (var f in Main.All())
        {
            string? global(uint ins, int register) => Op(ins) == 5 && A(ins) == register && Bx(ins) < f.Constants.Count ? f.Constants[Bx(ins)].AsString : null;
            var code = f.Instructions;
            for (int i = 0; i < code.Count; i++)
            {
                if (Op(code[i]) != 11 || C(code[i]) is var c && (c < 250 || c - 250 >= f.Constants.Count) || f.Constants[C(code[i]) - 250].AsString is not { } method
                    || !methods.TryGetValue(method, out var function))
                    continue;
                int a = A(code[i]);
                if (i + 3 >= code.Count || global(code[i + 1], a + 2) is null || global(code[i + 2], a + 3) != "TARGET_SELF"
                    || Op(code[i + 3]) != 25 || A(code[i + 3]) != a || B(code[i + 3]) != 4)
                {
                    left++;
                    continue;
                }
                int k = f.Constants.FindIndex(x => x.AsString == function);
                if (k < 0)
                {
                    k = f.Constants.Count;
                    f.Constants.Add(Constant.Text(function));
                }
                uint first = code[i + 1];
                code[i] = ((uint)(a + 1) << 24) | ((uint)B(code[i]) << 15);
                code[i + 1] = 5u | ((uint)a << 24) | ((uint)k << 6);
                code[i + 2] = first;
                code[i + 3] = (code[i + 3] & ~(0x1FFu << 15)) | (3u << 15);
                changed++;
            }
        }
        return changed;
    }

    /// <summary>
    /// Calls <c>ai:method(...)</c> with as many values as <paramref name="methods"/> says get one more number after them
    /// (method -> values given, number added): a LOADK before the CALL, and every jump over it goes one instruction
    /// further (one to the CALL itself lands on the LOADK). A call with another count, or with an open one ("..."), stays
    /// and is counted in <paramref name="left"/>. Returns how many calls changed.
    /// </summary>
    public int AddArguments(IReadOnlyDictionary<string, (int Given, double Added)> methods, out int left)
    {
        int changed = 0;
        left = 0;
        foreach (var f in Main.All())
        {
            var code = f.Instructions;
            for (int i = 0; i < code.Count; i++)
            {
                if (Op(code[i]) != 11 || C(code[i]) is var c && (c < 250 || c - 250 >= f.Constants.Count) || f.Constants[C(code[i]) - 250].AsString is not { } method
                    || !methods.TryGetValue(method, out var more))
                    continue;
                int a = A(code[i]), added = a + 2 + more.Given;   // Ra the function, Ra+1 ai, then the values
                int call = code.FindIndex(i + 1, x => Op(x) is 25 or 26 && A(x) == a);
                if (call < 0 || B(code[call]) != more.Given + 2 || added >= 250)
                {
                    left++;
                    continue;
                }
                int k = f.Constants.FindIndex(x => x.AsNumber == more.Added);
                if (k < 0)
                {
                    k = f.Constants.Count;
                    f.Constants.Add(Constant.Number(more.Added));
                }
                code[call] = (code[call] & ~(0x1FFu << 15)) | ((uint)(more.Given + 3) << 15);
                InsertBefore(code, call, LoadK(k) | ((uint)added << 24));
                f.Fixed[7] = (byte)Math.Max(f.Fixed[7], added + 1);   // maxstacksize
                changed++;
            }
        }
        return changed;
    }

    /// <summary>
    /// Calls <c>x:method(...)</c> with <paramref name="given"/> values of which the one numbered <paramref name="argument"/>
    /// (from 1) is the global <paramref name="value"/> become <c>function(x, ...)</c> with the same values: SELF becomes
    /// MOVE and GETGLOBAL, and every jump over it goes one instruction further. The name read any other way is counted in
    /// <paramref name="left"/>. Returns how many calls changed.
    /// </summary>
    public int CallInstead(string method, int argument, string value, int given, string function, out int left)
    {
        int changed = 0;
        left = 0;
        foreach (var f in Main.All())
        {
            var code = f.Instructions;
            for (int i = 0; i < code.Count; i++)
            {
                if (Op(code[i]) != 5 || Bx(code[i]) >= f.Constants.Count || f.Constants[Bx(code[i])].AsString != value)
                    continue;
                int a = A(code[i]) - 1 - argument, start = a < 0 ? -1 : code.FindLastIndex(i, x => Op(x) == 11 && A(x) == a), end = code.FindIndex(i, x => Op(x) == 25);
                // Nothing but the values between the two, so no jump can land inside with the old function at hand.
                if (start < 0 || end != start + given + 1 || A(code[end]) != a || B(code[end]) != given + 2 || C(code[start]) - 250 is var m && (m < 0 || m >= f.Constants.Count)
                    || f.Constants[C(code[start]) - 250].AsString != method)
                {
                    left++;
                    continue;
                }
                int k = f.Constants.FindIndex(x => x.AsString == function);
                if (k < 0)
                {
                    k = f.Constants.Count;
                    f.Constants.Add(Constant.Text(function));
                }
                int owner = B(code[start]);
                code[start] = 5u | ((uint)a << 24) | ((uint)k << 6);
                InsertBefore(code, start, ((uint)(a + 1) << 24) | ((uint)owner << 15));
                i++;
                changed++;
            }
        }
        return changed;
    }

    /// <summary>Puts an instruction in at <paramref name="at"/>; jumps (JMP, FORLOOP, TFORPREP) keep their targets, and one to <paramref name="at"/> reaches the new one.</summary>
    private static void InsertBefore(List<uint> code, int at, uint instruction)
    {
        const int zero = 131071;
        for (int i = 0; i < code.Count; i++)
        {
            if (Op(code[i]) is not (20 or 28 or 30))
                continue;
            int target = i + 1 + Bx(code[i]) - zero, from = i >= at ? i + 1 : i, to = target > at ? target + 1 : target;
            code[i] = (code[i] & ~(0x3FFFFu << 6)) | ((uint)(to - from - 1 + zero) << 6);
        }
        code.Insert(at, instruction);
    }

    /// <summary>CLOSURE (opcode 34): A = register, Bx = index of the nested function.</summary>
    public const int ClosureOp = 34;

    /// <summary>
    /// The functions the main chunk defines as globals ("function Name(...)": CLOSURE Ra, F(n) then SETGLOBAL Ra, K(name)),
    /// by name; the last definition wins, as when the file runs.
    /// </summary>
    public Dictionary<string, Function> GlobalFunctions()
    {
        var result = new Dictionary<string, Function>(StringComparer.Ordinal);
        var code = Main.Instructions;
        var inRegister = new Dictionary<int, Function>();
        foreach (var i in code)
        {
            if (Op(i) == ClosureOp && Bx(i) < Main.Functions.Count)
                inRegister[A(i)] = Main.Functions[Bx(i)];
            else if (Op(i) == 7 && Bx(i) < Main.Constants.Count && Main.Constants[Bx(i)].AsString is { } name)
            {
                if (inRegister.TryGetValue(A(i), out var f))
                    result[name] = f;
                else
                    result.Remove(name);
            }
        }
        return result;
    }

    /// <summary>
    /// The functions the main chunk puts into goals of its own ("RegisterTableGoal(GOAL_X, ...)", then "Goal.Activate =
    /// function ..."), by the goal's name and theirs.
    /// </summary>
    public Dictionary<(string Goal, string Name), Function> TableGoals()
    {
        var result = new Dictionary<(string, string), Function>();
        var inRegister = new Dictionary<int, Function>();
        string? global = null, goal = null;
        string? Text(int k) => k >= 0 && k < Main.Constants.Count ? Main.Constants[k].AsString : null;
        foreach (var i in Main.Instructions)
        {
            if (Op(i) == 5)
            {
                if (global == "RegisterTableGoal")
                    goal = Text(Bx(i));
                global = Text(Bx(i));
            }
            else if (Op(i) == ClosureOp && Bx(i) < Main.Functions.Count)
                inRegister[A(i)] = Main.Functions[Bx(i)];
            else if (Op(i) == 9 && goal is not null && Text(B(i) - 250) is { } name && inRegister.TryGetValue(C(i), out var f))
                result[(goal, name)] = f;
        }
        return result;
    }

    /// <summary>
    /// Puts <paramref name="with"/> where the main chunk makes <paramref name="function"/>, under whatever name or goal it
    /// has. False when the main chunk doesn't make it, or either takes something from the file around it (an upvalue).
    /// </summary>
    public bool Replace(Function function, Function with)
    {
        int at = Main.Functions.FindIndex(f => ReferenceEquals(f, function));
        if (at < 0 || Upvalues(function) > 0 || Upvalues(with) > 0)
            return false;
        Main.Functions[at] = with;
        return true;
    }

    /// <summary>
    /// Whether two functions are the same code: instructions, constants and nested functions (names aside). The line the
    /// function starts on (fixed bytes 0-3) doesn't count: DS3's and Elden Ring's table_ai_common.lua have the very same
    /// RegisterTableGoal on other lines, and up to 2026-11-27 that made it "different", so ported scripts called a lifted
    /// Ds3_RegisterTableGoal while their file loaded, before the lifted file had (Gundyr's goal was never registered).
    /// </summary>
    public static bool SameCode(Function a, Function b) =>
        a.Fixed.AsSpan(4).SequenceEqual(b.Fixed.AsSpan(4)) && a.Instructions.SequenceEqual(b.Instructions) && a.Constants.SequenceEqual(b.Constants)
        && a.Functions.Count == b.Functions.Count && a.Functions.Zip(b.Functions).All(p => SameCode(p.First, p.Second));

    /// <summary>The globals a function and the functions nested in it read.</summary>
    public static IEnumerable<string> ReadGlobals(Function function) => function.All()
        .SelectMany(f => f.Instructions.Where(i => Op(i) == 5).Select(i => Bx(i) < f.Constants.Count ? f.Constants[Bx(i)].AsString : null))
        .OfType<string>().Distinct(StringComparer.Ordinal);

    /// <summary>Upvalue count of a function (byte 4 of its fixed block; 0 for every top-level function in both games' AI files).</summary>
    public static int Upvalues(Function f) => f.Fixed[4];

    /// <summary>
    /// The values a top-level function's upvalues hold when <paramref name="source"/>'s main chunk makes it, when each is
    /// a file-level local that the main chunk sets once with LOADK and never changes: DS3's common_battle_func.lua starts
    /// with "local MAX_ACT = 99" and its Common_Battle_Activate and Common_Clear_Param read it as an upvalue. Null when
    /// the function isn't made by the main chunk or an upvalue is anything else (a table, a changing local).
    /// In Lua 5.0 a CLOSURE is followed by one pseudo-instruction per upvalue: MOVE with B = the enclosing register.
    /// </summary>
    public static List<Constant>? UpvalueConstants(HksChunk source, Function f)
    {
        int nups = Upvalues(f);
        if (nups == 0)
            return [];
        var code = source.Main.Instructions;
        int fi = source.Main.Functions.IndexOf(f);
        int at = code.FindIndex(i => Op(i) == ClosureOp && Bx(i) == fi);
        if (fi < 0 || at < 0 || at + nups >= code.Count)
            return null;
        var pseudo = PseudoInstructions(source.Main);
        var values = new List<Constant>();
        for (int u = 0; u < nups; u++)
        {
            uint bind = code[at + 1 + u];
            if (Op(bind) != 0)
                return null;
            int reg = B(bind);
            int setAt = -1;
            for (int i = 0; i < code.Count; i++)
            {
                if (pseudo.Contains(i) || !Writes(code[i], reg))
                    continue;
                if (setAt >= 0 || i > at || Op(code[i]) != 1)
                    return null;
                setAt = i;
            }
            if (setAt < 0 || Bx(code[setAt]) >= source.Main.Constants.Count)
                return null;
            values.Add(source.Main.Constants[Bx(code[setAt])]);
        }
        return values;
    }

    /// <summary>B operand (bits 15-23).</summary>
    public static int B(uint instruction) => (int)((instruction >> 15) & 0x1FF);

    /// <summary>C operand (bits 6-14).</summary>
    public static int C(uint instruction) => (int)((instruction >> 6) & 0x1FF);

    /// <summary>Indices of the upvalue pseudo-instructions after each CLOSURE (never run themselves).</summary>
    private static HashSet<int> PseudoInstructions(Function main)
    {
        var result = new HashSet<int>();
        var code = main.Instructions;
        for (int i = 0; i < code.Count; i++)
            if (Op(code[i]) == ClosureOp && Bx(code[i]) < main.Functions.Count)
                for (int u = 1; u <= Upvalues(main.Functions[Bx(code[i])]); u++)
                    result.Add(i + u);
        return result;
    }

    /// <summary>
    /// Whether a Lua 5.0 instruction may write register <paramref name="reg"/> (conservative: calls and loops count as
    /// writing every register from A up).
    /// </summary>
    private static bool Writes(uint ins, int reg)
    {
        int a = A(ins);
        return Op(ins) switch
        {
            0 or 1 or 2 or 4 or 5 or 6 or 10 or 12 or 13 or 14 or 15 or 16 or 17 or 18 or 19 or 24 or 28 or ClosureOp => reg == a,
            3 => reg >= a && reg <= B(ins),          // LOADNIL A..B
            11 or 30 => reg == a || reg == a + 1,   // SELF, TFORPREP
            25 or 26 or 29 => reg >= a,             // CALL, TAILCALL, TFORLOOP
            _ => false,                             // SETGLOBAL, SETUPVAL, SETTABLE, JMP, EQ/LT/LE, RETURN, SETLIST(O), CLOSE
        };
    }

    /// <summary>
    /// A chunk that only defines the given top-level functions, in the layout both games' common files use for their
    /// main chunk: CLOSURE R0, F(n); SETGLOBAL R0, K(name) for each, then RETURN. The header and the main function's
    /// fixed block are the source file's. A function with upvalues gets them back as they were in its file
    /// (<see cref="UpvalueConstants"/>): LOADK R1.., then the CLOSURE binds those registers. Any other upvalue throws.
    /// </summary>
    public static HksChunk Lifted(HksChunk source, IReadOnlyList<(string Name, Function Function)> functions)
    {
        var main = new Function { Name = source.Main.Name, Fixed = (byte[])source.Main.Fixed.Clone() };
        int stack = 2;
        for (int n = 0; n < functions.Count; n++)
        {
            var (name, f) = functions[n];
            var ups = UpvalueConstants(source, f)
                ?? throw new InvalidDataException($"{name} uses upvalues that aren't constants of its file and can't be lifted out of it");
            for (int u = 0; u < ups.Count; u++)
            {
                main.Instructions.Add(LoadK(main.Constants.Count) | ((uint)(u + 1) << 24));
                main.Constants.Add(ups[u]);
            }
            main.Instructions.Add((uint)ClosureOp | ((uint)n << 6));
            for (int u = 0; u < ups.Count; u++)
                main.Instructions.Add((uint)(u + 1) << 15);   // MOVE pseudo-instruction: upvalue u = R(u + 1)
            stack = Math.Max(stack, ups.Count + 1);
            main.Instructions.Add(SetGlobal(main.Constants.Count));
            main.Constants.Add(Constant.Text(name));
            main.Functions.Add(f);
        }
        main.Instructions.Add(Return);
        main.Fixed[7] = (byte)Math.Max(main.Fixed[7], stack);   // maxstacksize
        return new HksChunk { Header = (byte[])source.Header.Clone(), Main = main };
    }

    /// <summary>Whether <paramref name="f"/>, a top-level function of <paramref name="source"/>, can be lifted out of it.</summary>
    public static bool Liftable(HksChunk source, Function f) => UpvalueConstants(source, f) is not null;

    /// <summary>Every string constant in every function.</summary>
    public IEnumerable<string> Strings() => Main.All().SelectMany(f => f.Constants).Select(c => c.AsString).OfType<string>();

    // ---- goal_list.lua: a flat list of "GOAL_X = number" ----

    /// <summary>
    /// LOADK R0, K(n) as goal_list writes it. Instructions are 32-bit: opcode in bits 0-5, an 18-bit constant index
    /// (Bx) in bits 6-23, register A in bits 24-31 (read off DS3's 223000_battle main chunk: GETGLOBAL R1 K1 is
    /// 0x01000045, LOADK R2 K2 is 0x02000081).
    /// </summary>
    public static uint LoadK(int constant) => 1u | ((uint)constant << 6);

    /// <summary>SETGLOBAL R0, K(n) (opcode 7).</summary>
    public static uint SetGlobal(int constant) => 7u | ((uint)constant << 6);

    /// <summary>RETURN with no values, the last instruction of every main chunk in both games' AI files.</summary>
    public const uint Return = 0x801B;

    /// <summary>
    /// The numeric globals a goal list assigns (name -> value), read from its LOADK / SETGLOBAL pairs. Throws when the
    /// main function is anything else, so a changed file format is noticed instead of being half-read.
    /// </summary>
    public Dictionary<string, double> NumericGlobals()
    {
        var f = Main;
        var result = new Dictionary<string, double>(StringComparer.Ordinal);
        var code = f.Instructions;
        if (code.Count == 0 || code[^1] != Return || code.Count % 2 != 1 || f.Functions.Count > 0)
            throw new InvalidDataException("not a flat list of global assignments (goal_list layout)");
        for (int i = 0; i + 1 < code.Count; i += 2)
        {
            if (Op(code[i]) != 1 || Op(code[i + 1]) != 7 || A(code[i]) != A(code[i + 1]))
                throw new InvalidDataException($"instruction {i} is not LOADK + SETGLOBAL");
            int k = Bx(code[i]), g = Bx(code[i + 1]);
            if (k >= f.Constants.Count || g >= f.Constants.Count || f.Constants[k].AsNumber is not { } value || f.Constants[g].AsString is not { } name)
                throw new InvalidDataException($"instruction {i} names a constant the list doesn't have");
            result[name] = value;
        }
        return result;
    }

    /// <summary>Adds "name = value" assignments in front of the final RETURN, in the goal list's own pattern.</summary>
    public int AddNumericGlobals(IEnumerable<(string Name, double Value)> globals)
    {
        var have = NumericGlobals();
        var f = Main;
        var tail = f.Instructions[^1];
        f.Instructions.RemoveAt(f.Instructions.Count - 1);
        int added = 0;
        foreach (var (name, value) in globals)
        {
            if (have.ContainsKey(name))
                continue;
            have[name] = value;
            int g = f.Constants.Count;
            f.Constants.Add(Constant.Text(name));
            f.Constants.Add(Constant.Number(value));
            if (g + 1 >= 1 << 18)
                throw new InvalidDataException("the goal list would hold more constants than LOADK can reach");
            f.Instructions.Add(LoadK(g + 1));
            f.Instructions.Add(SetGlobal(g));
            added++;
        }
        f.Instructions.Add(tail);
        return added;
    }
}
