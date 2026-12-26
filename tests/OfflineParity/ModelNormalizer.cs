using System.Buffers.Binary;
using System.Text;
using Google.Protobuf;

// SentencePiece ModelProto.normalizer_spec.precompiled_charsmap is a serialized
// Darts double-array trie followed by NUL-terminated UTF-8 replacements.
internal sealed class ModelNormalizer
{
    private readonly uint[] trie;
    private readonly byte[] replacements;

    internal ModelNormalizer(string path)
    {
        static byte[] Field(byte[] message, int field)
        {
            using var input = new CodedInputStream(message);
            for (uint tag; (tag = input.ReadTag()) != 0;)
            {
                if (tag == (field << 3 | 2)) return input.ReadBytes().ToByteArray();
                input.SkipLastField();
            }
            throw new InvalidDataException($"Missing model field {field}");
        }
        var map = Field(Field(File.ReadAllBytes(path), 3), 2);
        int size = BinaryPrimitives.ReadInt32LittleEndian(map);
        if (size <= 0 || size % 4 != 0 || size > map.Length - 4) throw new InvalidDataException("Invalid charsmap");
        trie = new uint[size / 4];
        for (int i = 0; i < trie.Length; i++)
            trie[i] = BinaryPrimitives.ReadUInt32LittleEndian(map.AsSpan(4 + 4*i));
        replacements = map[(4 + size)..];
    }

    private static uint Offset(uint value) => (value >> 10) << (int)((value & 0x200) >> 6);

    internal string Normalize(string text)
    {
        var input = Encoding.UTF8.GetBytes(text);
        using var output = new MemoryStream();
        for (int pos = 0; pos < input.Length;)
        {
            uint state = Offset(trie[0]);
            int consumed = 0, replacement = 0;
            for (int i = pos; i < input.Length; i++)
            {
                state ^= input[i];
                var unit = trie[state];
                if ((unit & 0x800000ff) != input[i]) break;
                state ^= Offset(unit);
                if ((unit & 0x100) != 0)
                {
                    consumed = i-pos+1;
                    replacement = (int)(trie[state] & 0x7fffffff);
                }
            }
            if (consumed == 0)
            {
                Rune.DecodeFromUtf8(input.AsSpan(pos), out _, out consumed);
                output.Write(input, pos, consumed);
            }
            else
            {
                int end = Array.IndexOf(replacements, (byte)0, replacement);
                output.Write(replacements, replacement, end-replacement);
            }
            pos += consumed;
        }
        return Encoding.UTF8.GetString(output.ToArray());
    }
}
