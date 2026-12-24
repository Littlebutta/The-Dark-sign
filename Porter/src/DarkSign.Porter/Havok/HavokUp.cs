using System.Collections;
using System.Numerics;
using System.Reflection;
using System.Text.RegularExpressions;
using HKLib.hk2018;

namespace DarkSign.Porter.Havok;

/// <summary>
/// Copies a DS3 Havok object (Havok 2014, read by Smithbox's HKX2, MIT) into Elden Ring's class of the same name
/// (Havok 2018, 12AvengerA's HKLib, MIT), with everything it points at. Both libraries name a class's fields as Havok does, so a
/// field goes to the field of its name. What differs in how the two write the same thing is handled here:
/// a class inside a class (hclSimClothDataParticleData is hclSimClothData.ParticleData), fixed arrays (m_x_0, m_x_1, …
/// are m_x[]), number and enum widths, and a bone transform (HKX2 keeps its three vectors in a matrix's rows).
/// Fields only one of the games has are the caller's to deal with: they are listed in <see cref="Left"/> (DS3's,
/// not copied) and <see cref="Unset"/> (Elden Ring's, at their default), and <see cref="After"/> runs on every object
/// once its fields are copied.
/// </summary>
public sealed class HavokUp
{
    /// <summary>DS3 fields Elden Ring's class doesn't have, as Class.field.</summary>
    public SortedSet<string> Left { get; } = new(StringComparer.Ordinal);
    /// <summary>Elden Ring fields DS3's class doesn't have, as Class.field.</summary>
    public SortedSet<string> Unset { get; } = new(StringComparer.Ordinal);
    /// <summary>Called with the DS3 object and its copy once the copy's fields are filled.</summary>
    public Action<object, object>? After { get; init; }

    private readonly Dictionary<object, object> done = new(ReferenceEqualityComparer.Instance);

    // HKLib's classes by their name without the dot of a class inside a class, as HKX2 names them.
    private static readonly Lazy<Dictionary<string, Type>> Types = new(() => typeof(hkRootLevelContainer).Assembly.GetTypes()
        .Where(t => t.Namespace == "HKLib.hk2018" && !t.IsGenericType && t.FullName is not null)
        .GroupBy(t => t.FullName!["HKLib.hk2018.".Length..].Replace("+", "")).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal));

    /// <summary>One field of Elden Ring's class and where it comes from: a field of DS3's, or its numbered fields.</summary>
    private sealed record Pair(FieldInfo To, FieldInfo[] From, bool Numbered);
    private static readonly Dictionary<(Type, Type), (Pair[] Pairs, string[] Left, string[] Unset)> Plans = new();

    /// <summary>The Elden Ring copy of a DS3 object; the same copy each time it is asked for the same object.</summary>
    public T Up<T>(object ds3) where T : class => (T)Object(ds3, typeof(T));

    private object Object(object ds3, Type wanted)
    {
        if (done.TryGetValue(ds3, out var made))
            return made;
        var type = Types.Value.GetValueOrDefault(ds3.GetType().Name) ?? throw new InvalidDataException($"Elden Ring's Havok has no {ds3.GetType().Name}");
        if (!wanted.IsAssignableFrom(type))
            throw new InvalidDataException($"{ds3.GetType().Name} where Elden Ring's Havok has a {wanted.Name}");
        var er = Activator.CreateInstance(type)!;
        done[ds3] = er;
        var (pairs, left, unset) = PlanOf(ds3.GetType(), type);
        Left.UnionWith(left);
        Unset.UnionWith(unset);
        foreach (var pair in pairs)
        {
            if (pair.Numbered)
                Numbered(pair, ds3, er);
            else if (Value(pair.From[0].GetValue(ds3), pair.To.FieldType, pair.To) is { } value)
                pair.To.SetValue(er, value);
        }
        After?.Invoke(ds3, er);
        return er;
    }

    private void Numbered(Pair pair, object ds3, object er)
    {
        var array = (Array)pair.To.GetValue(er)!;
        if (array is hkPackedVector3[] packed && packed.Length * 4 == pair.From.Length)
        {
            // Skinned blocks: DS3 lists the four shorts of its 16 packed vectors one after the other.
            for (int i = 0; i < packed.Length; i++)
            {
                packed[i] = new hkPackedVector3();
                for (int k = 0; k < 4; k++)
                    packed[i].m_values[k] = (short)pair.From[i * 4 + k].GetValue(ds3)!;
            }
            return;
        }
        if (array.Length != pair.From.Length)
            throw new InvalidDataException($"{pair.To.DeclaringType!.Name}.{pair.To.Name} holds {array.Length} values, DS3's {pair.From.Length}");
        for (int i = 0; i < array.Length; i++)
            array.SetValue(Value(pair.From[i].GetValue(ds3), array.GetType().GetElementType()!, pair.To), i);
    }

    private object? Value(object? from, Type to, FieldInfo field)
    {
        if (from is null)
            return null;
        if (to.IsInstanceOfType(from) && (from is string || from.GetType().IsValueType))
            return from;
        if (to.IsEnum)
            return Enum.ToObject(to, Number(from));
        if (to == typeof(bool))
            return Convert.ToInt64(Number(from)) != 0;
        if (to.IsPrimitive)
            return from is float or double or bool ? Convert.ChangeType(from, to) : Whole(Number(from), to);
        if (from is HKX2.hkBitField bits)
        {
            // DS3's files leave rubbish in the last word's unused bits, Elden Ring's zeros.
            var words = bits.m_storage.m_words.ToList();
            if (bits.m_storage.m_numBits % 32 is > 0 and var used && words.Count > 0)
                words[^1] &= (1u << used) - 1;
            return new hkBitField { m_storage = new() { m_words = words, m_numBits = bits.m_storage.m_numBits } };
        }
        if (from is Matrix4x4 rows && typeof(hkQsTransform).IsAssignableTo(to))
            return new hkQsTransform
            {
                m_translation = new Vector4(rows.M11, rows.M12, rows.M13, rows.M14),
                m_rotation = new Quaternion(rows.M21, rows.M22, rows.M23, rows.M24),
                m_scale = new Vector4(rows.M31, rows.M32, rows.M33, rows.M34),
            };
        if (from is IList list && to.IsGenericType && to.GetGenericTypeDefinition() == typeof(List<>))
        {
            var result = (IList)Activator.CreateInstance(to)!;
            foreach (var item in list)
                result.Add(Value(item, to.GetGenericArguments()[0], field));
            return result;
        }
        if (from.GetType().IsClass && from is not (string or IList))
            return Object(from, to);
        throw new InvalidDataException($"{field.DeclaringType!.Name}.{field.Name} is a {to.Name}, DS3's a {from.GetType().Name}");
    }

    private static object Number(object from) => from is Enum ? Convert.ChangeType(from, Enum.GetUnderlyingType(from.GetType())) : from;

    /// <summary>The same bits in another whole number type (DS3's 255 is Elden Ring's -1 where one signs what the other doesn't).</summary>
    private static object Whole(object from, Type to)
    {
        long bits = from is ulong u ? unchecked((long)u) : Convert.ToInt64(from);
        return Type.GetTypeCode(to) switch
        {
            TypeCode.Byte => unchecked((byte)bits),
            TypeCode.SByte => unchecked((sbyte)bits),
            TypeCode.Int16 => unchecked((short)bits),
            TypeCode.UInt16 => unchecked((ushort)bits),
            TypeCode.Int32 => unchecked((int)bits),
            TypeCode.UInt32 => unchecked((uint)bits),
            TypeCode.Int64 => bits,
            TypeCode.UInt64 => unchecked((ulong)bits),
            _ => Convert.ChangeType(from, to),
        };
    }

    private static (Pair[] Pairs, string[] Left, string[] Unset) PlanOf(Type ds3, Type er)
    {
        lock (Plans)
        {
            if (Plans.TryGetValue((ds3, er), out var known))
                return known;
            var from = ds3.GetFields(BindingFlags.Public | BindingFlags.Instance).ToDictionary(f => f.Name, StringComparer.Ordinal);
            var numbered = from.Values.Select(f => (Field: f, Match: Regex.Match(f.Name, @"^(.+)_(\d+)$"))).Where(x => x.Match.Success)
                .GroupBy(x => x.Match.Groups[1].Value).ToDictionary(g => g.Key, g => g.OrderBy(x => int.Parse(x.Match.Groups[2].Value)).Select(x => x.Field).ToArray(), StringComparer.Ordinal);
            var pairs = new List<Pair>();
            var unset = new List<string>();
            foreach (var to in er.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (from.Remove(to.Name, out var same))
                    pairs.Add(new Pair(to, [same], false));
                else if (to.FieldType.IsArray && numbered.TryGetValue(to.Name, out var parts))
                {
                    pairs.Add(new Pair(to, parts, true));
                    foreach (var part in parts)
                        from.Remove(part.Name);
                }
                else
                    unset.Add($"{er.Name}.{to.Name}");
            }
            return Plans[(ds3, er)] = (pairs.ToArray(), from.Keys.Select(name => $"{ds3.Name}.{name}").ToArray(), unset.ToArray());
        }
    }
}
