using System.Runtime.InteropServices;
using MQNet.Interop;

namespace MQNet;

/// <summary>
/// Wraps the mq native engine. Create once, call Eval multiple times, then Dispose.
/// For single-query convenience, use <see cref="Mq.Query(string)"/> or <see cref="Mq.Query(MarkdownTag)"/> instead.
/// </summary>
public sealed class MqEngine : IDisposable
{
    private IntPtr _enginePtr;
    private bool _disposed;

    /// <summary>Creates a new mq engine instance.</summary>
    /// <exception cref="InvalidOperationException">If the native engine could not be created.</exception>
    public MqEngine()
    {
        _enginePtr = NativeMethods.MqCreate();
        if (_enginePtr == IntPtr.Zero)
            throw new InvalidOperationException("Failed to create mq native engine.");
    }

    /// <summary>
    /// Evaluates a mq query against Markdown input.
    /// </summary>
    /// <param name="query">The mq query string (e.g. ".h1", ".code(\"rust\")").</param>
    /// <param name="input">The input content to query.</param>
    /// <param name="format">Input format (default: Markdown).</param>
    /// <returns>The query result.</returns>
    /// <exception cref="ObjectDisposedException">If this engine has been disposed.</exception>
    /// <exception cref="MqException">If the query fails.</exception>
    public MqResult Eval(string query, string input, InputFormat format = InputFormat.Markdown)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(input);

        var nativeResult = NativeMethods.MqEval(_enginePtr, query, input, format.ToNativeString());
        try
        {
            if (nativeResult.ErrorMsg != IntPtr.Zero)
            {
                var errorMsg = Marshal.PtrToStringUTF8(nativeResult.ErrorMsg) ?? "Unknown error";
                throw new MqException(errorMsg);
            }

            return MarshalResult(nativeResult);
        }
        finally
        {
            NativeMethods.MqFreeResult(nativeResult);
        }
    }

    /// <summary>
    /// Converts HTML to Markdown.
    /// </summary>
    /// <param name="html">The HTML content to convert.</param>
    /// <param name="options">Optional conversion options.</param>
    /// <returns>The Markdown representation of the HTML.</returns>
    /// <exception cref="MqException">If conversion fails.</exception>
    public static string HtmlToMarkdown(string html, ConversionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(html);

        // Encode BaseUrl as a null-terminated UTF-8 byte array so we can pin it.
        // A null BaseUrl means the native side will use the HTML <base href> element.
        byte[]? baseUrlBytes = options?.BaseUrl is { } url
            ? System.Text.Encoding.UTF8.GetBytes(url + '\0')
            : null;

        IntPtr resultPtr;
        IntPtr errorMsgPtr;

        if (baseUrlBytes is not null)
        {
            var handle = System.Runtime.InteropServices.GCHandle.Alloc(
                baseUrlBytes, System.Runtime.InteropServices.GCHandleType.Pinned);
            try
            {
                var nativeOptions = new MqConversionOptionsNative
                {
                    ExtractScriptsAsCodeBlocks = options!.ExtractScriptsAsCodeBlocks,
                    GenerateFrontMatter        = options.GenerateFrontMatter,
                    UseTitleAsH1               = options.UseTitleAsH1,
                    BaseUrl                    = handle.AddrOfPinnedObject()
                };
                resultPtr = NativeMethods.MqHtmlToMarkdown(html, nativeOptions, out errorMsgPtr);
            }
            finally
            {
                handle.Free();
            }
        }
        else
        {
            var nativeOptions = options is null
                ? default
                : new MqConversionOptionsNative
                {
                    ExtractScriptsAsCodeBlocks = options.ExtractScriptsAsCodeBlocks,
                    GenerateFrontMatter        = options.GenerateFrontMatter,
                    UseTitleAsH1               = options.UseTitleAsH1,
                    BaseUrl                    = IntPtr.Zero
                };
            resultPtr = NativeMethods.MqHtmlToMarkdown(html, nativeOptions, out errorMsgPtr);
        }

        if (resultPtr == IntPtr.Zero)
        {
            var errorMsg = errorMsgPtr != IntPtr.Zero
                ? Marshal.PtrToStringUTF8(errorMsgPtr) ?? "HTML conversion failed"
                : "HTML conversion failed";
            if (errorMsgPtr != IntPtr.Zero)
                NativeMethods.MqFreeString(errorMsgPtr);
            throw new MqException(errorMsg);
        }

        var markdown = Marshal.PtrToStringUTF8(resultPtr) ?? "";
        NativeMethods.MqFreeString(resultPtr);
        return markdown;
    }

    // ── Version ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Returns the version string of the native mq-ffi library (e.g. <c>"0.10.2"</c>).
    /// This is backed by a static C string; it is safe to call at any time.
    /// </summary>
    public static string Version
    {
        get
        {
            var ptr = NativeMethods.MqVersion();
            return ptr == IntPtr.Zero ? "" : Marshal.PtrToStringUTF8(ptr) ?? "";
        }
    }

    // ── Engine configuration ──────────────────────────────────────────────────

    /// <summary>
    /// Sets the maximum call stack depth for mq function calls.
    /// Use this to guard against runaway recursion in untrusted queries.
    /// </summary>
    /// <param name="maxDepth">
    /// The maximum number of nested function calls allowed. Passing 0 does nothing and keeps the
    /// current limit; it does not mean "unlimited".
    /// </param>
    /// <exception cref="ObjectDisposedException">If this engine has been disposed.</exception>
    public void SetMaxCallStackDepth(uint maxDepth)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        NativeMethods.MqSetMaxCallStackDepth(_enginePtr, maxDepth);
    }

    /// <summary>
    /// Sets the maximum wall-clock time a single <see cref="Eval"/> call may run, to guard
    /// against non-terminating untrusted queries. When exceeded, <see cref="Eval"/> throws
    /// <see cref="MqException"/>. The deadline is checked periodically, so it may be
    /// overshot slightly. The default is no timeout.
    /// </summary>
    /// <param name="timeout">
    /// The maximum run time. <see cref="TimeSpan.Zero"/> disables the timeout. Must not be negative.
    /// Positive values shorter than one millisecond are rounded up to one millisecond.
    /// </param>
    /// <exception cref="ObjectDisposedException">If this engine has been disposed.</exception>
    /// <exception cref="ArgumentOutOfRangeException">If <paramref name="timeout"/> is negative.</exception>
    public void SetTimeout(TimeSpan timeout)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentOutOfRangeException.ThrowIfLessThan(timeout, TimeSpan.Zero);
        // A positive timeout shorter than 1 ms would truncate to 0 and silently disable the limit.
        var ms = timeout > TimeSpan.Zero && timeout.TotalMilliseconds < 1
            ? 1UL
            : (ulong)timeout.TotalMilliseconds;
        NativeMethods.MqSetTimeoutMs(_enginePtr, ms);
    }

    /// <summary>
    /// Returns <see langword="true"/> if the native library catches panics at the API boundary,
    /// or <see langword="false"/> if it was built with <c>panic = "abort"</c> (e.g. a plain
    /// <c>cargo build --release</c>), in which case any internal panic terminates the host process.
    /// Check this before running untrusted queries.
    /// </summary>
    public static bool IsPanicSafe => NativeMethods.MqIsPanicSafe();

    /// <summary>
    /// Sets the file-system search paths used to resolve module imports.
    /// Replaces any previously configured search paths.
    /// </summary>
    /// <param name="paths">One or more directory paths to search.</param>
    /// <exception cref="ObjectDisposedException">If this engine has been disposed.</exception>
    /// <exception cref="ArgumentNullException">If <paramref name="paths"/> is null.</exception>
    public void SetSearchPaths(IReadOnlyList<string> paths)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(paths);
        MarshalStringArray(paths, (ptr, len) =>
            NativeMethods.MqSetSearchPaths(_enginePtr, ptr, (UIntPtr)len));
    }

    /// <summary>
    /// Defines a named string variable that mq code can reference by name.
    /// Calling this again with the same name overwrites the previous value.
    /// </summary>
    /// <param name="name">Variable name. Must be a valid mq identifier and not a keyword.</param>
    /// <param name="value">String value to associate with the name.</param>
    /// <exception cref="ObjectDisposedException">If this engine has been disposed.</exception>
    /// <exception cref="ArgumentNullException">If <paramref name="name"/> or <paramref name="value"/> is null.</exception>
    /// <exception cref="MqException">
    /// If <paramref name="name"/> is not a valid identifier or is a keyword. Earlier versions
    /// ignored such a call silently, so the variable was simply never defined.
    /// </exception>
    public void DefineStringValue(string name, string value)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(value);
        var status = NativeMethods.MqDefineStringValueEx(_enginePtr, name, value, out var errorPtr);
        ThrowIfStatusError(status, errorPtr);
    }

    /// <summary>
    /// Defines a named variable from a JSON document, so mq code can reference it by name.
    /// JSON <c>null</c>, booleans, numbers, strings, arrays and objects become the matching mq
    /// values (objects become dicts). Calling this again with the same name overwrites the
    /// previous value.
    /// </summary>
    /// <param name="name">Variable name. Must be a valid mq identifier and not a keyword.</param>
    /// <param name="json">A JSON document, e.g. <c>{"a": [1, 2]}</c>.</param>
    /// <exception cref="ObjectDisposedException">If this engine has been disposed.</exception>
    /// <exception cref="ArgumentNullException">If <paramref name="name"/> or <paramref name="json"/> is null.</exception>
    /// <exception cref="MqException">If the name is invalid or <paramref name="json"/> is malformed.</exception>
    public void DefineJsonValue(string name, string json)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(json);
        var status = NativeMethods.MqDefineJsonValueEx(_enginePtr, name, json, out var errorPtr);
        ThrowIfStatusError(status, errorPtr);
    }

    /// <summary>
    /// Namespace-imports a module by name (equivalent to mq's <c>import name</c>).
    /// The module's definitions are then accessible as <c>name::function()</c>.
    /// </summary>
    /// <param name="moduleName">The module name to import.</param>
    /// <exception cref="ObjectDisposedException">If this engine has been disposed.</exception>
    /// <exception cref="ArgumentNullException">If <paramref name="moduleName"/> is null.</exception>
    /// <exception cref="MqException">If the module cannot be found or fails to load.</exception>
    public void ImportModule(string moduleName)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(moduleName);
        var errorPtr = NativeMethods.MqImportModule(_enginePtr, moduleName);
        ThrowIfError(errorPtr);
    }

    /// <summary>
    /// Loads a module into the calling scope (equivalent to mq's <c>include name</c>).
    /// The module's definitions are accessible without a namespace prefix.
    /// </summary>
    /// <param name="moduleName">The module name to load.</param>
    /// <exception cref="ObjectDisposedException">If this engine has been disposed.</exception>
    /// <exception cref="ArgumentNullException">If <paramref name="moduleName"/> is null.</exception>
    /// <exception cref="MqException">If the module cannot be found or fails to load.</exception>
    public void LoadModule(string moduleName)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(moduleName);
        var errorPtr = NativeMethods.MqLoadModule(_enginePtr, moduleName);
        ThrowIfError(errorPtr);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_enginePtr != IntPtr.Zero)
        {
            NativeMethods.MqDestroy(_enginePtr);
            _enginePtr = IntPtr.Zero;
        }
    }

    // ── Private helpers ───────────────────────────────────────────────────────

    /// <summary>
    /// If <paramref name="errorPtr"/> is non-zero, reads the error message, frees the native string,
    /// and throws <see cref="MqException"/>.
    /// </summary>
    private static void ThrowIfError(IntPtr errorPtr)
    {
        if (errorPtr == IntPtr.Zero) return;
        var message = Marshal.PtrToStringUTF8(errorPtr) ?? "Unknown error";
        NativeMethods.MqFreeString(errorPtr);
        throw new MqException(message);
    }

    /// <summary>
    /// For an <c>_ex</c> native call: does nothing when <paramref name="status"/> is <c>MQ_OK</c> (0),
    /// otherwise reads the message from <paramref name="errorPtr"/>, frees the native error,
    /// and throws <see cref="MqException"/>.
    /// </summary>
    private static void ThrowIfStatusError(int status, IntPtr errorPtr)
    {
        if (status == 0)
        {
            // Defensive: free any error handed back alongside a success status.
            if (errorPtr != IntPtr.Zero) NativeMethods.MqErrorFree(errorPtr);
            return;
        }

        string? message = null;
        if (errorPtr != IntPtr.Zero)
        {
            var messagePtr = NativeMethods.MqErrorMessage(errorPtr);
            message = messagePtr == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(messagePtr);
            NativeMethods.MqErrorFree(errorPtr);
        }
        throw new MqException(string.IsNullOrEmpty(message) ? $"mq call failed with status {status}" : message);
    }

    /// <summary>
    /// Marshals a managed string list to a native <c>char**</c> and invokes <paramref name="action"/>.
    /// Pinned memory is released before this method returns.
    /// </summary>
    private static unsafe void MarshalStringArray(IReadOnlyList<string> items, Action<IntPtr, int> action)
    {
        int count = items.Count;
        if (count == 0)
        {
            action(IntPtr.Zero, 0);
            return;
        }

        // Encode each string as a null-terminated UTF-8 byte array
        var encodings = new byte[count][];
        for (int i = 0; i < count; i++)
            encodings[i] = System.Text.Encoding.UTF8.GetBytes(items[i] + '\0');

        // Pin each encoding and build the pointer array
        var handles = new System.Runtime.InteropServices.GCHandle[count];
        var ptrs    = new IntPtr[count];
        try
        {
            for (int i = 0; i < count; i++)
            {
                handles[i] = System.Runtime.InteropServices.GCHandle.Alloc(
                    encodings[i], System.Runtime.InteropServices.GCHandleType.Pinned);
                ptrs[i] = handles[i].AddrOfPinnedObject();
            }
            fixed (IntPtr* ptrArray = ptrs)
            {
                action((IntPtr)ptrArray, count);
            }
        }
        finally
        {
            foreach (var h in handles)
                if (h.IsAllocated) h.Free();
        }
    }

    private static MqResult MarshalResult(MqResultNative native)
    {
        var rawLen = (ulong)native.ValuesLen;
        if (rawLen > (ulong)Array.MaxLength)
            throw new InvalidOperationException($"Native result length {rawLen} exceeds maximum.");
        var count = (int)rawLen;

        if (count == 0 || native.Values == IntPtr.Zero)
            return new MqResult([]);

        var values = new List<string>(count);
        for (int i = 0; i < count; i++)
        {
            var ptrToStr = Marshal.ReadIntPtr(native.Values, i * IntPtr.Size);
            var s = Marshal.PtrToStringUTF8(ptrToStr) ?? "";
            if (s.Length > 0)
                values.Add(s);
        }
        return new MqResult(values);
    }
}
