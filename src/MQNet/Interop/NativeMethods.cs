using System.Runtime.InteropServices;

namespace MQNet.Interop;

/// <summary>
/// Native struct matching mq-ffi's MqResult (repr(C)):
///   values:     *mut *mut c_char  (pointer to array of C string pointers)
///   values_len: usize             (number of strings)
///   error_msg:  *mut c_char       (null on success)
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct MqResultNative
{
    public IntPtr  Values;     // char**
    public UIntPtr ValuesLen;  // size_t
    public IntPtr  ErrorMsg;   // char*
}

/// <summary>
/// Native struct matching mq-ffi's MqConversionOptions (repr(C)).
/// Each bool is a single byte (Rust bool = 1 byte in C ABI).
/// With DisableRuntimeMarshalling, bool fields are marshalled as 1 byte.
/// base_url is a nullable UTF-8 C string pointer (*const c_char); null means "not set".
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct MqConversionOptionsNative
{
    public bool    ExtractScriptsAsCodeBlocks;
    public bool    GenerateFrontMatter;
    public bool    UseTitleAsH1;
    public IntPtr  BaseUrl;  // *const c_char — caller-owned, must remain pinned during the call
}

internal static partial class NativeMethods
{
    // Library name — .NET resolves to mq_ffi.dll / libmq_ffi.so / libmq_ffi.dylib
    private const string LibName = "mq_ffi";

    /// <summary>Creates a new mq engine. Must be freed with mq_destroy.</summary>
    [LibraryImport(LibName, EntryPoint = "mq_create")]
    internal static partial IntPtr MqCreate();

    /// <summary>Destroys an mq engine.</summary>
    [LibraryImport(LibName, EntryPoint = "mq_destroy")]
    internal static partial void MqDestroy(IntPtr enginePtr);

    /// <summary>
    /// Evaluates a mq query. The returned MqResultNative MUST be freed with MqFreeResult.
    /// Strings are UTF-8 encoded.
    /// </summary>
    [LibraryImport(LibName, EntryPoint = "mq_eval",
        StringMarshalling = StringMarshalling.Utf8)]
    internal static partial MqResultNative MqEval(
        IntPtr enginePtr,
        string code,
        string input,
        string inputFormat);

    /// <summary>Frees an MqResultNative returned by MqEval.</summary>
    [LibraryImport(LibName, EntryPoint = "mq_free_result")]
    internal static partial void MqFreeResult(MqResultNative result);

    /// <summary>Frees a C string allocated by Rust.</summary>
    [LibraryImport(LibName, EntryPoint = "mq_free_string")]
    internal static partial void MqFreeString(IntPtr str);

    /// <summary>
    /// Converts HTML to Markdown. Returns null on error and sets errorMsg.
    /// The returned string and errorMsg MUST be freed with MqFreeString.
    /// </summary>
    [LibraryImport(LibName, EntryPoint = "mq_html_to_markdown",
        StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr MqHtmlToMarkdown(
        string html,
        MqConversionOptionsNative options,
        out IntPtr errorMsg);

    // ── v0.6.x additions ────────────────────────────────────────────────────

    /// <summary>
    /// Returns the mq-ffi library version as a static UTF-8 string.
    /// The returned pointer is static and must NOT be freed.
    /// </summary>
    [LibraryImport(LibName, EntryPoint = "mq_version")]
    internal static partial IntPtr MqVersion();

    /// <summary>Sets the maximum call stack depth. Has no effect if enginePtr is null.</summary>
    [LibraryImport(LibName, EntryPoint = "mq_set_max_call_stack_depth")]
    internal static partial void MqSetMaxCallStackDepth(IntPtr enginePtr, uint maxDepth);

    /// <summary>
    /// Sets the module search paths. paths is an array of length pathsLen of
    /// UTF-8 C strings. Has no effect if enginePtr is null.
    /// </summary>
    [LibraryImport(LibName, EntryPoint = "mq_set_search_paths")]
    internal static partial void MqSetSearchPaths(IntPtr enginePtr, IntPtr paths, UIntPtr pathsLen);

    /// <summary>
    /// Injects a named string variable accessible from mq code. Has no effect if enginePtr is null.
    /// </summary>
    [LibraryImport(LibName, EntryPoint = "mq_define_string_value",
        StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void MqDefineStringValue(IntPtr enginePtr, string name, string value);

    /// <summary>
    /// Namespace-imports a module by name. Returns null on success,
    /// or a heap-allocated error string that must be freed with MqFreeString.
    /// </summary>
    [LibraryImport(LibName, EntryPoint = "mq_import_module",
        StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr MqImportModule(IntPtr enginePtr, string moduleName);

    /// <summary>
    /// Loads a module into the calling scope. Returns null on success,
    /// or a heap-allocated error string that must be freed with MqFreeString.
    /// </summary>
    [LibraryImport(LibName, EntryPoint = "mq_load_module",
        StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr MqLoadModule(IntPtr enginePtr, string moduleName);

    // ── v0.10.x additions ───────────────────────────────────────────────────

    /// <summary>
    /// Sets the maximum wall-clock time, in milliseconds, a single mq_eval call may run.
    /// 0 (MQ_NO_TIMEOUT) disables the timeout. Has no effect if enginePtr is null.
    /// </summary>
    [LibraryImport(LibName, EntryPoint = "mq_set_timeout_ms")]
    internal static partial void MqSetTimeoutMs(IntPtr enginePtr, ulong timeoutMs);

    /// <summary>
    /// Returns true if panics are caught at the API boundary, false if the native library
    /// was built with panic = "abort" (where any panic aborts the host process).
    /// </summary>
    [LibraryImport(LibName, EntryPoint = "mq_is_panic_safe")]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static partial bool MqIsPanicSafe();

    // ── v0.10.2 additions ───────────────────────────────────────────────────

    /// <summary>
    /// Defines a string variable. Returns an mq_status_t (0 = MQ_OK). On failure, if err is
    /// non-null, an error is stored in err that must be freed with MqErrorFree.
    /// </summary>
    [LibraryImport(LibName, EntryPoint = "mq_define_string_value_ex",
        StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int MqDefineStringValueEx(
        IntPtr enginePtr, string name, string value, out IntPtr err);

    /// <summary>
    /// Defines a variable from a JSON string. Returns an mq_status_t (0 = MQ_OK).
    /// Error handling is the same as MqDefineStringValueEx.
    /// </summary>
    [LibraryImport(LibName, EntryPoint = "mq_define_json_value_ex",
        StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int MqDefineJsonValueEx(
        IntPtr enginePtr, string name, string json, out IntPtr err);

    /// <summary>
    /// Returns the short error message. The string is owned by the error and valid until
    /// MqErrorFree; it must NOT be freed separately. Returns null if error is null.
    /// </summary>
    [LibraryImport(LibName, EntryPoint = "mq_error_message")]
    internal static partial IntPtr MqErrorMessage(IntPtr error);

    /// <summary>Frees an error returned through an err out-parameter. No-op if null.</summary>
    [LibraryImport(LibName, EntryPoint = "mq_error_free")]
    internal static partial void MqErrorFree(IntPtr error);
}
