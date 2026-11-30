namespace MQNet;

/// <summary>Input format for mq query evaluation.</summary>
public enum InputFormat
{
    /// <summary>CommonMark / GFM Markdown (default).</summary>
    Markdown,
    /// <summary>Markdown with JSX (MDX).</summary>
    Mdx,
    /// <summary>HTML — auto-converted to Markdown before querying.</summary>
    Html,
    /// <summary>Plain text, split by lines.</summary>
    Text,
    /// <summary>
    /// Raw string, no parsing: the whole input is passed to the query as a single string value.
    /// Requires mq 0.10.1 or later; earlier native libraries reject this format.
    /// </summary>
    Raw,
    /// <summary>
    /// No input: the query runs against a single empty string and the supplied input is ignored.
    /// Useful for queries that only build values. Requires mq 0.10.1 or later.
    /// </summary>
    Null
}

internal static class InputFormatExtensions
{
    internal static string ToNativeString(this InputFormat format) => format switch
    {
        InputFormat.Markdown => "markdown",
        InputFormat.Mdx      => "mdx",
        InputFormat.Html     => "html",
        InputFormat.Text     => "text",
        InputFormat.Raw      => "raw",
        InputFormat.Null     => "null",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null)
    };
}
