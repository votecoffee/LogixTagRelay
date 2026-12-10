using System.Buffers.Binary;
using System.Text;

namespace LogixTagRelay.Logix;

internal sealed record NativeUdtMember(string Name, ushort Type, ushort Metadata, int Offset);

internal sealed record NativeUdtTemplate(string Name, int Size, List<NativeUdtMember> Members)
{
    internal static NativeUdtTemplate Parse(int id, byte[] bytes)
    {
        if (bytes.Length < 14 || U16(bytes, 0) != id) throw new FormatException("Invalid UDT template identity/header.");
        int size = I32(bytes, 6), count = U16(bytes, 10), names = checked(14 + count * 8);
        if (size < 1 || size > 16 * 1024 * 1024 || count < 1 || count > 20000 || names > bytes.Length)
            throw new FormatException("Invalid UDT size/member count.");
        string name = CString(bytes, ref names).Split(';')[0];
        var members = new List<NativeUdtMember>();
        for (int i = 0; i < count; i++)
        {
            int at = 14 + i * 8;
            int offset = I32(bytes, at + 4);
            if (offset >= size) throw new FormatException("Native member offset lies outside the template.");
            members.Add(new(CString(bytes, ref names), U16(bytes, at + 2), U16(bytes, at), offset));
        }
        if (members.Select(m => m.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != count)
            throw new FormatException("Duplicate native UDT member names.");
        return new(name, size, members);
    }

    private static ushort U16(byte[] bytes, int at) => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(at));
    private static int I32(byte[] bytes, int at)
    {
        int value = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(at));
        return value >= 0 ? value : throw new FormatException("Invalid negative native UDT size or offset.");
    }

    private static string CString(byte[] bytes, ref int at)
    {
        int end = Array.IndexOf(bytes, (byte)0, at);
        if (end < 0) throw new FormatException("Unterminated UDT name.");
        string value = Encoding.ASCII.GetString(bytes, at, end - at);
        at = end + 1;
        return value;
    }
}
