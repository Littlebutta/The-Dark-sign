using System.Buffers.Binary;
using System.Text;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// Writes functions in the compiled behaviour script format <see cref="BehaviourScript"/> reads, in the instruction forms
/// Elden Ring's own c9997.hks is compiled to (read off that file, 2026-12-24; opcode names after katalash's DSLuaDecompiler,
/// MIT, LuaHksOps). An instruction is a big-endian word: opcode in bits 25-31, A 0-7, C 8-16, B 17-24, Bx 8-24; C with bit 8
/// set is a constant. A global is read with GETGLOBAL_MEM (91) and a data word (76) naming two nil constants the game fills in as
/// a cache; a call without arguments has an opcode of its own (69). Numbers are 32-bit floats, so an ID has to be one
/// a float holds exactly (up to 16,777,216).
/// </summary>
public static class BehaviourCode
{
    public abstract record Expr;
    public sealed record Num(double Value) : Expr;
    public sealed record Str(string Text) : Expr;
    /// <summary>A global variable (TRUE, DAMAGE_LEVEL_NONE, a function).</summary>
    public sealed record Glob(string Name) : Expr;
    /// <summary>The function's own parameter, from 0.</summary>
    public sealed record Arg(int Index) : Expr;
    /// <summary>A call of a global function, or of one in a table ("math.random").</summary>
    public sealed record Call(string Function, params Expr[] Args) : Expr;

    /// <summary>Left == Right, or Left &lt;= Right (a number); <paramref name="Holds"/> false turns it round.</summary>
    public sealed record Test(Expr Left, Expr Right, bool AtMost = false, bool Holds = true);

    public enum End { GoOn, Return, ReturnValue }

    /// <summary>
    /// One step of a function: when every group holds (a group holds when one of its tests does), make the calls, then go on
    /// to the next step, return, or return a value.
    /// </summary>
    public sealed record Step(IReadOnlyList<Test[]> When, IReadOnlyList<Call> Do, End End = End.GoOn, Expr? Value = null);

    internal const int OpCall = 2, OpEq = 4, OpMove = 7, OpReturn = 9, OpLoadK = 25, OpSetGlobal = 27, OpJmp = 28, OpLe = 58, OpClosure = 66,
        OpCallConstant = 3, OpCallNoArgs = 69, OpGetField = 73, OpData = 76, OpGetGlobalMem = 91;

    /// <summary>The largest whole number up to which a 32-bit float holds every ID.</summary>
    public const int MaxId = 1 << 24;

    private static uint Abc(int op, int a, int b, int c) => (uint)(op << 25 | b << 17 | c << 8 | a);
    private static uint Abx(int op, int a, int bx) => (uint)(op << 25 | bx << 8 | a);

    /// <summary>A function's instructions and constants while they are written.</summary>
    internal sealed class Writer
    {
        public readonly List<uint> Code = [];
        public readonly List<BehaviourScript.Constant> Constants = [];
        private readonly Dictionary<string, int> _texts = new(StringComparer.Ordinal), _caches = new(StringComparer.Ordinal);
        private readonly Dictionary<float, int> _numbers = [];
        public int MaxRegister = 1;

        public Writer() { }

        /// <summary>Goes on with a script's own chunk: its constants stay where they are.</summary>
        public Writer(BehaviourScript.Function f)
        {
            Constants.AddRange(f.Constants);
            for (int i = 0; i < Constants.Count; i++)
                if (Constants[i] is { Type: 4, Text: { } t })
                    _texts.TryAdd(t, i);
        }

        private int Add(BehaviourScript.Constant c)
        {
            Constants.Add(c);
            return Constants.Count - 1;
        }

        public int Text(string text) => _texts.TryGetValue(text, out int k) ? k : _texts[text] = Add(new BehaviourScript.Constant(4, [], text));

        public int Number(double value)
        {
            float f = (float)value;
            if (value == Math.Floor(value) && Math.Abs(value) > MaxId || double.IsNaN(value))
                throw new ArgumentOutOfRangeException(nameof(value), $"{value} is not a number a behaviour script can hold");
            if (_numbers.TryGetValue(f, out int k))
                return k;
            var raw = new byte[4];
            BinaryPrimitives.WriteSingleBigEndian(raw, f);
            return _numbers[f] = Add(new BehaviourScript.Constant(3, raw, null));
        }

        private int Register(int r)
        {
            if (r > 250)
                throw new InvalidDataException("behaviour function needs too many registers");
            MaxRegister = Math.Max(MaxRegister, r);
            return r;
        }

        public void Global(int register, string name)
        {
            int k = Text(name);
            Code.Add(Abx(OpGetGlobalMem, Register(register), k));
            Code.Add(Abx(OpData, 0x14, Cache(name)));
        }

        // The two nil constants the game keeps a global's place in.
        private int Cache(string name)
        {
            if (!_caches.TryGetValue(name, out int cache))
            {
                cache = Add(new BehaviourScript.Constant(0, [], null));
                Add(new BehaviourScript.Constant(0, [], null));
                _caches[name] = cache;
            }
            return cache;
        }

        /// <summary>The instruction at <paramref name="at"/> reads another global.</summary>
        public void Rename(int at, string name)
        {
            if (at < 0 || at + 1 >= Code.Count || Code[at] >> 25 != OpGetGlobalMem || Code[at + 1] >> 25 != OpData)
                throw new InvalidDataException($"behaviour function reads no global at instruction {at}");
            Code[at] = Abx(OpGetGlobalMem, (int)(Code[at] & 0xFF), Text(name));
            Code[at + 1] = Abx(OpData, (int)(Code[at + 1] & 0xFF), Cache(name));
        }

        /// <summary>The instruction at <paramref name="at"/> loads another number.</summary>
        public void Reload(int at, double value)
        {
            if (at < 0 || Code[at] >> 25 != OpLoadK)
                throw new InvalidDataException($"behaviour function loads no constant at instruction {at}");
            Code[at] = Abx(OpLoadK, (int)(Code[at] & 0xFF), Number(value));
        }

        public void SetGlobal(int register, string name) => Code.Add(Abx(OpSetGlobal, Register(register), Text(name)));

        public void Closure(int register, int child) => Code.Add(Abx(OpClosure, Register(register), child));

        /// <summary>Puts an expression's value in a register, using the ones above it on the way.</summary>
        public void Load(Expr e, int register)
        {
            switch (e)
            {
                case Num n: Code.Add(Abx(OpLoadK, Register(register), Number(n.Value))); break;
                case Str s: Code.Add(Abx(OpLoadK, Register(register), Text(s.Text))); break;
                case Glob g: Global(register, g.Name); break;
                case Arg a: Code.Add(Abc(OpMove, Register(register), a.Index, 0)); break;
                case Call c: Invoke(c, register, results: 1); break;
                default: throw new ArgumentException($"no code for {e.GetType().Name}");
            }
        }

        public void Invoke(Call call, int register, int results)
        {
            int dot = call.Function.IndexOf('.');
            Global(register, dot < 0 ? call.Function : call.Function[..dot]);
            if (dot >= 0)
            {
                Code.Add(Abc(OpGetField, register, register, Text(call.Function[(dot + 1)..])));
                Code.Add(Abx(OpData, 0, 0));
                Code.Add(Abx(OpData, 0, 0));
            }
            for (int i = 0; i < call.Args.Length; i++)
                Load(call.Args[i], register + 1 + i);
            Code.Add(Abc(call.Args.Length == 0 ? OpCallNoArgs : OpCall, register, call.Args.Length + 1, results + 1));
        }

        /// <summary>The test, then the jump taken when it comes out as <paramref name="jumpWhen"/>; returns the jump's place.</summary>
        public int JumpWhen(Test test, bool jumpWhen, int register)
        {
            Load(test.Left, register);
            int right;
            if (test.Right is Num n && Number(n.Value) is < 256 and var k)
                right = 0x100 | k;
            else if (test.AtMost)
                throw new ArgumentException("a <= test compares with a number");
            else
                Load(test.Right, right = register + 1);
            // The jump behind the test is skipped when its outcome isn't A.
            Code.Add(Abc(test.AtMost ? OpLe : OpEq, jumpWhen == test.Holds ? 1 : 0, register, right));
            Code.Add(Abx(OpJmp, 0, 0));
            return Code.Count - 1;
        }

        public void Land(int jump) => Code[jump] = Abx(OpJmp, 0, Code.Count - jump - 1 + 0xFFFF);

        public void Return(int register, bool value) => Code.Add(Abc(OpReturn, register, value ? 2 : 1, 0));

        public byte[] Bytes()
        {
            var b = new byte[Code.Count * 4];
            for (int i = 0; i < Code.Count; i++)
                BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(i * 4), Code[i]);
            return b;
        }
    }

    /// <summary>A function of <paramref name="steps"/>, the last of which returns.</summary>
    public static BehaviourScript.Function Build(string name, int parameters, IEnumerable<Step> steps)
    {
        var w = new Writer { MaxRegister = Math.Max(1, parameters) };
        int free = parameters; // the registers the parameters don't sit in
        foreach (var step in steps)
        {
            var skip = new List<int>();
            foreach (var group in step.When)
            {
                var hold = new List<int>();
                for (int i = 0; i < group.Length - 1; i++)
                    hold.Add(w.JumpWhen(group[i], true, free));
                skip.Add(w.JumpWhen(group[^1], false, free));
                hold.ForEach(w.Land);
            }
            foreach (var call in step.Do)
                w.Invoke(call, free, results: 0);
            if (step.End == End.ReturnValue)
                w.Load(step.Value ?? throw new ArgumentException($"{name}: a returned value is missing"), free);
            if (step.End != End.GoOn)
                w.Return(step.End == End.ReturnValue ? free : 0, step.End == End.ReturnValue);
            skip.ForEach(w.Land);
        }
        w.Return(0, false); // the compiler ends every function with one
        var head = new byte[17];
        BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(4), (uint)parameters);
        BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(9), (uint)w.MaxRegister + 1);
        return new BehaviourScript.Function
        {
            Name = name, Head = head, Instructions = (uint)w.Code.Count, Code = w.Bytes(), Constants = w.Constants, Tail = Debug(name, w.Code.Count),
        };
    }

    // The debug data: 1, the number of line entries, no locals, no upvalues, first and last line, no source path, the name, lines.
    private static byte[] Debug(string name, int instructions)
    {
        var text = Encoding.UTF8.GetBytes(name);
        var b = new byte[24 + 8 + 8 + text.Length + 1 + instructions * 4];
        BinaryPrimitives.WriteUInt32BigEndian(b, 1);
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(4), (uint)instructions);
        BinaryPrimitives.WriteUInt64BigEndian(b.AsSpan(32), (ulong)text.Length + 1);
        text.CopyTo(b, 40);
        return b;
    }

    /// <summary>
    /// Puts <paramref name="replacements"/> in front of a script's shared functions: when the script has run, each global
    /// function of that name is the new one, and the one there before is still there as <paramref name="former"/>'s name for it. Run
    /// again over functions that are already replaced, it changes nothing. The main chunk must end in a plain return.
    /// </summary>
    public static void Replace(BehaviourScript script, IReadOnlyList<BehaviourScript.Function> replacements, Func<string, string> former, Func<string, string> current)
    {
        var main = script.Main;
        var w = AtTheEnd(main, registers: 2);
        foreach (var f in replacements)
        {
            // if F ~= current(F) then former(F) = F; F = the new function; current(F) = F end
            w.Global(0, f.Name!);
            w.Global(1, current(f.Name!));
            w.Code.Add(Abc(OpEq, 1, 0, 1));
            int over = w.Code.Count;
            w.Code.Add(Abx(OpJmp, 0, 0));
            w.SetGlobal(0, former(f.Name!));
            w.Closure(0, main.Functions.Count);
            w.SetGlobal(0, f.Name!);
            w.SetGlobal(0, current(f.Name!));
            w.Land(over);
            main.Functions.Add(f);
        }
        Finish(main, w);
    }

    /// <summary>Gives a script global functions of names nothing else has.</summary>
    public static void Define(BehaviourScript script, IReadOnlyList<BehaviourScript.Function> functions)
    {
        if (functions.Count == 0)
            return;
        var main = script.Main;
        var w = AtTheEnd(main, registers: 1);
        foreach (var f in functions)
        {
            w.Closure(0, main.Functions.Count);
            w.SetGlobal(0, f.Name!);
            main.Functions.Add(f);
        }
        Finish(main, w);
    }

    private static Writer AtTheEnd(BehaviourScript.Function main, int registers)
    {
        if (main.Code.Length < 4 || BinaryPrimitives.ReadUInt32BigEndian(main.Code.AsSpan(main.Code.Length - 4)) != Abc(OpReturn, 0, 1, 0))
            throw new InvalidDataException("the behaviour script's main chunk doesn't end in a plain return");
        if (BinaryPrimitives.ReadUInt32BigEndian(main.Head.AsSpan(9)) < registers)
            throw new InvalidDataException($"the behaviour script's main chunk has fewer than {registers} registers");
        return new Writer(main);
    }

    private static void Finish(BehaviourScript.Function main, Writer w)
    {
        main.Code = [.. main.Code[..^4], .. w.Bytes(), .. main.Code[^4..]];
        main.Constants = w.Constants;
        main.Tail = BehaviourScript.WithLines(main.Tail, (int)main.Instructions, w.Code.Count);
        main.Instructions += (uint)w.Code.Count;
    }
}
