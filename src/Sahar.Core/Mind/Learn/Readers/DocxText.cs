using System.IO.Compression;
using System.Text;
using System.Xml;

namespace Sahar.Core.Mind.Learn.Readers;

/// <summary>A Word file's paragraphs (word/document.xml). No DTD, and a zip that unpacks past the cap is too big.</summary>
public static class DocxText
{
    private const long MaxXml = 40L << 20;
    private const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    public static ReadResult Read(byte[] file)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(file), ZipArchiveMode.Read);
            if (zip.GetEntry("word/document.xml") is not { } entry) return ReadResult.Bad(ReadCode.Unreadable);
            if (entry.Length > MaxXml) return ReadResult.Bad(ReadCode.TooBig);
            var b = new StringBuilder();
            using var s = entry.Open();
            using var x = XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxXml });
            bool text = false;
            while (x.Read())
            {
                if (x.NodeType == XmlNodeType.Element && x.NamespaceURI == W)
                {
                    text = x.LocalName == "t" && !x.IsEmptyElement;
                    if (x.LocalName == "tab") b.Append('\t');
                    else if (x.LocalName is "br" or "cr") b.Append('\n');
                }
                else if (x.NodeType == XmlNodeType.EndElement && x.NamespaceURI == W)
                {
                    if (x.LocalName == "t") text = false;
                    else if (x.LocalName == "p") b.Append("\n\n");
                }
                else if (text && x.NodeType is XmlNodeType.Text or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace)
                {
                    if (text) b.Append(x.Value);
                }
                if (b.Length > ReadResult.MaxChars * 2) return ReadResult.Bad(ReadCode.TooBig);
            }
            return ReadResult.Of(ArabicFix.Fold(b.ToString()));
        }
        catch (Exception e) when (e is InvalidDataException or XmlException or IOException or NotSupportedException) { return ReadResult.Bad(ReadCode.Unreadable); }
    }
}
