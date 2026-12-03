using System.Text;

namespace Sahar.Core.Mind.Learn.Readers;

/// <summary>Text and Markdown as they are: UTF-8, UTF-16 with its mark, or old Arabic Windows (1256).</summary>
public static class PlainText
{
    public static ReadResult Read(byte[] file)
    {
        if (file.Length == 0) return ReadResult.Bad(ReadCode.Empty);
        if (file.Length > ReadResult.MaxChars * 4L) return ReadResult.Bad(ReadCode.TooBig);
        string text;
        if (file is [0xFF, 0xFE, ..]) text = Encoding.Unicode.GetString(file, 2, file.Length - 2);
        else if (file is [0xFE, 0xFF, ..]) text = Encoding.BigEndianUnicode.GetString(file, 2, file.Length - 2);
        else if (file.Contains((byte)0)) return ReadResult.Bad(ReadCode.Unreadable);
        else
        {
            try { text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(file).TrimStart('﻿'); }
            catch (DecoderFallbackException) { text = CodePagesEncodingProvider.Instance.GetEncoding(1256)!.GetString(file); }
        }
        return ReadResult.Of(text);
    }
}
