using System;
using System.Text;
using System.Text.Unicode;
using LamuFlix.Core.Pipeline;

namespace LamuFlix.Core.Features.Subtitles;

public static class SubtitleTextDecoder
{
    private const int Windows1252CodePage = 1252;
    private const byte Utf8BomFirst = 0xEF;
    private const byte Utf8BomSecond = 0xBB;
    private const byte Utf8BomThird = 0xBF;

    private const bool EmitUtf8Identifier = false;
    private const bool ThrowOnInvalidBytes = false;

    private static readonly UTF8Encoding StrictUtf8 =
        new(encoderShouldEmitUTF8Identifier: EmitUtf8Identifier, throwOnInvalidBytes: ThrowOnInvalidBytes);

    public static string Decode(ReadOnlySpan<byte> payload)
    {
        if (HasUnsupportedByteOrderMark(payload))
        {
            throw UnsupportedEncoding();
        }

        var body = StripUtf8ByteOrderMark(payload);
        return NormalizeNewlines(
            Utf8.IsValid(body)
                ? StrictUtf8.GetString(body)
                : DecodeWindows1252(body));
    }

    public static bool IsStrictUtf8(ReadOnlySpan<byte> payload) => Utf8.IsValid(payload);

    public static bool HasUtf8ByteOrderMark(ReadOnlySpan<byte> payload) =>
        payload.Length >= 3 && payload[0] == Utf8BomFirst && payload[1] == Utf8BomSecond && payload[2] == Utf8BomThird;

    private static bool HasUnsupportedByteOrderMark(ReadOnlySpan<byte> payload) =>
        HasUtf16ByteOrderMark(payload) || HasUtf32ByteOrderMark(payload);

    private static bool HasUtf16ByteOrderMark(ReadOnlySpan<byte> payload) =>
        payload.Length >= 2
        && ((payload[0] == 0xFF && payload[1] == 0xFE)
            || (payload[0] == 0xFE && payload[1] == 0xFF));

    private static bool HasUtf32ByteOrderMark(ReadOnlySpan<byte> payload) =>
        payload.Length >= 4
        && payload[0] == 0x00 && payload[1] == 0x00 && payload[2] == 0xFE && payload[3] == 0xFF;

    private static ReadOnlySpan<byte> StripUtf8ByteOrderMark(ReadOnlySpan<byte> payload) =>
        HasUtf8ByteOrderMark(payload) ? payload[3..] : payload;

    private static string DecodeWindows1252(ReadOnlySpan<byte> payload)
    {
        var encoding = CodePagesEncodingProvider.Instance.GetEncoding(Windows1252CodePage)
                       ?? throw UnsupportedEncoding();
        return encoding.GetString(payload);
    }

    private static string NormalizeNewlines(string value) =>
        value.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    private static ValidationException UnsupportedEncoding() =>
        new(SubtitlePayloadErrors.Create());
}
