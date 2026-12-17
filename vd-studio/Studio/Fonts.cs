using PdfSharp.Fonts;
using System.Buffers.Binary;
namespace VD;

class ReportFonts : IFontResolver
{
    public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic) => new(isBold ? "VD Bold" : "VD Normal");
    public byte[] GetFont(string faceName)
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        string file = Path.Combine(root, faceName == "VD Bold" ? "msyhbd.ttc" : "msyh.ttc");
        if (!File.Exists(file))
            return File.ReadAllBytes(Path.Combine(root, "simhei.ttf"));
        byte[] src = File.ReadAllBytes(file);
        // TTC 首个字体的表偏移相对于整个集合，保留原数据位置并复制目录。
        int off = BinaryPrimitives.ReadInt32BigEndian(src.AsSpan(12));
        int count = BinaryPrimitives.ReadUInt16BigEndian(src.AsSpan(off + 4));
        Array.Copy(src, off, src, 0, 12 + count * 16);
        return src;
    }
}
