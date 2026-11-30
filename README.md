# MQNet

[![Tests](https://github.com/panuoksala/mqnet/actions/workflows/tests.yml/badge.svg)](https://github.com/panuoksala/mqnet/actions/workflows/tests.yml)
[![CI](https://github.com/panuoksala/mqnet/actions/workflows/ci.yml/badge.svg)](https://github.com/panuoksala/mqnet/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/MQNet.svg)](https://www.nuget.org/packages/MQNet)

A .NET wrapper for [mq](https://github.com/harehare/mq) — a jq-like query tool for Markdown. Query headings, code blocks, paragraphs, and more using a simple, composable query language.

## How it works

MQNet is a thin managed wrapper around the native `mq-ffi` library, which is compiled from the [mq](https://github.com/harehare/mq) Rust crate. At runtime, .NET's P/Invoke loads the platform-native binary (`mq_ffi.dll` / `libmq_ffi.so` / `libmq_ffi.dylib`) and marshals calls across the native boundary.

The package ships in two layers:

- **`MQNet`** — the managed API you reference in your project.
- **`MQNet.Runtime.<rid>`** — thin packages containing only the native binary for a specific platform (e.g. `MQNet.Runtime.linux-x64`). NuGet's [runtime identifier graph](https://learn.microsoft.com/en-us/dotnet/core/rid-catalog) selects the right one automatically at restore time.

You only need to install `MQNet`; the correct native binary is pulled in automatically.

## Installation

```shell
dotnet add package MQNet
```

MQNet uses a split NuGet package model. The main package contains the managed library; native binaries are in separate runtime packages that NuGet resolves automatically based on your platform:

| Platform | Runtime Package |
|----------|----------------|
| Windows x64 | `MQNet.Runtime.win-x64` |
| Windows ARM64 | `MQNet.Runtime.win-arm64` |
| Linux x64 | `MQNet.Runtime.linux-x64` |
| Linux ARM64 | `MQNet.Runtime.linux-arm64` |
| macOS x64 | `MQNet.Runtime.osx-x64` |
| macOS ARM64 | `MQNet.Runtime.osx-arm64` |

## Quick Start

```csharp
using MQNet;

// Fluent API — quick one-shot queries
var result = Mq.Query(".h(1)")
    .On("# Hello\n\n## World\n\n# Another")
    .Run();

// result[0]  → "# Hello"
// result[1]  → "# Another"
// result.Text → "# Hello\n# Another"
```

## Usage

### Fluent API

```csharp
// Extract all H2 headings
var headings = Mq.Query(".h(2)").On(markdown).Run();

// Filter headings containing a word
var filtered = Mq.Query(".h | select(contains(\"API\"))").On(markdown).Run();

// Extract code blocks by language
var rustBlocks = Mq.Query(".code(\"rust\")").On(markdown).Run();

// Query from HTML input
var result = Mq.Query(".h(1)")
    .On("<h1>Title</h1><p>Body</p>")
    .WithFormat(InputFormat.Html)
    .Run();

// Query plain text line by line
var matches = Mq.Query("select(contains(\"error\"))")
    .On(logOutput)
    .WithFormat(InputFormat.Text)
    .Run();
```

### Typed Markdown Tags

Instead of writing raw mq selector strings, use `MarkdownTag` for strongly-typed, IntelliSense-discoverable selectors:

```csharp
// Before — raw strings (still supported)
Mq.Query(".h(1)").On(markdown).Run();
Mq.Query(".code(\"rust\")").On(markdown).Run();

// After — typed selectors
Mq.Query(MarkdownTag.H1).On(markdown).Run();
Mq.Query(MarkdownTag.H2).On(markdown).Run();
Mq.Query(MarkdownTag.AllHeadings).On(markdown).Run(); // all headings, any level
Mq.Query(MarkdownTag.Code).On(markdown).Run();       // all code blocks
Mq.Query(MarkdownTag.Link).On(markdown).Run();
Mq.Query(MarkdownTag.List).On(markdown).Run();
```

#### Well-known tags

| Tag | Selector | Description |
|-----|----------|-------------|
| `MarkdownTag.H1` – `MarkdownTag.H6` | `.h(1)` – `.h(6)` | Heading at a specific level |
| `MarkdownTag.AllHeadings` | `.h` | All headings (any level) |
| `MarkdownTag.Paragraph` / `MarkdownTag.Text` | `.text` | Paragraph / text nodes |
| `MarkdownTag.Code` | `.code` | All fenced code blocks |
| `MarkdownTag.InlineCode` | `.code_inline` | Inline code spans |
| `MarkdownTag.Link` | `.link` | Link nodes |
| `MarkdownTag.Image` | `.image` | Image nodes |
| `MarkdownTag.List` | `.list` | List items |
| `MarkdownTag.Blockquote` | `.blockquote` | Block quotes |
| `MarkdownTag.Table` | `.table` | Tables |
| `MarkdownTag.HorizontalRule` | `.horizontal_rule` | Horizontal rules |
| `MarkdownTag.LineBreak` | `.break` | Line breaks |
| `MarkdownTag.Footnote` | `.footnote` | Footnotes |
| `MarkdownTag.MathInline` | `.math_inline` | Inline math |
| `MarkdownTag.Html` | `.html` | Raw HTML nodes |

#### Factory methods

```csharp
// Language-filtered code blocks
Mq.Query(MarkdownTag.CodeBlock("rust")).On(markdown).Run();

// Heading at a specific level (1–6)
Mq.Query(MarkdownTag.HeadingLevel(3)).On(markdown).Run();

// Heading range — inclusive (both ends included)
Mq.Query(MarkdownTag.HeadingRange(1, 3)).On(markdown).Run();  // H1, H2, H3

// Heading range — C# Range syntax (exclusive end, follows C# Range convention)
Mq.Query(MarkdownTag.Heading(1..3)).On(markdown).Run();   // H1, H2 (NOT H3 — exclusive end)
Mq.Query(MarkdownTag.Heading(1..)).On(markdown).Run();    // H1–H6 (open end)
Mq.Query(MarkdownTag.Heading(^3..)).On(markdown).Run();   // H3–H6 (from-end index)
```

> **Range semantics note:** `HeadingRange(from, to)` uses **inclusive** bounds — `HeadingRange(1, 3)` selects H1, H2, and H3. `Heading(Range)` follows standard **C# Range** semantics with an exclusive end — `Heading(1..3)` selects H1 and H2 only.

#### Convenience methods

```csharp
// Shorthand for Mq.Query(MarkdownTag.HeadingLevel(1))
Mq.Heading(1).On(markdown).Run();

// Shorthand for Mq.Query(MarkdownTag.CodeBlock("rust"))
Mq.CodeBlock("rust").On(markdown).Run();
```

### MqEngine (reuse across multiple queries)

```csharp
using var engine = new MqEngine();

var h1 = engine.Eval(".h(1)", markdown);
var code = engine.Eval(".code", markdown);
var links = engine.Eval(".link", markdown);
```

### HTML to Markdown conversion

```csharp
// Basic conversion
string markdown = MqEngine.HtmlToMarkdown("<h1>Hello</h1><p>World</p>");

// With options
string markdown = MqEngine.HtmlToMarkdown(html, new ConversionOptions
{
    UseTitleAsH1 = true,
    GenerateFrontMatter = true,
    ExtractScriptsAsCodeBlocks = true
});
```

### Working with results

```csharp
MqResult result = Mq.Query(".h").On(markdown).Run();

result.Count       // number of matches
result[0]          // first match
result.Values      // IReadOnlyList<string>
result.Text        // all matches joined by "\n"

foreach (var item in result)
    Console.WriteLine(item);
```

### Plain text output (no Markdown formatting)

mq has a built-in `to_text()` function that strips Markdown formatting at the AST level. Use it by piping your query through `to_text`, or use the `WithPlainText()` convenience method on the fluent API:

```csharp
// Fluent API — WithPlainText() appends "| to_text" to the query
var result = Mq.Query(".h(1)")
    .On("# Hello **World**\n\n## Section")
    .WithPlainText()
    .Run();

// result[0] → "Hello World"  (no # or ** markers)

// Equivalent using MqEngine directly
using var engine = new MqEngine();
var result = engine.Eval(".h | to_text", "# Hello\n\n## World");

// result.Values → ["Hello", "World"]
```

### Injecting variables

Pass host values into a query without building the query string by hand:

```csharp
using var engine = new MqEngine();

engine.DefineStringValue("lang", "rust");
engine.DefineJsonValue("cfg", """{"limit": 2, "tags": ["a", "b"]}""");

var result = engine.Eval(".code(lang)", markdown);
var limit  = engine.Eval("cfg[\"limit\"]", "ignored", InputFormat.Text);   // ["2"]
```

Names must be valid mq identifiers and not keywords, and `DefineJsonValue` needs well-formed JSON.
Both throw `MqException` otherwise. (`DefineStringValue` silently ignored a bad name in earlier versions.)

### Running untrusted queries (v0.10+)

`MqEngine` has two guards for queries you don't control:

```csharp
using var engine = new MqEngine();

// Abort queries that run longer than 2 seconds (MqException is thrown from Eval)
engine.SetTimeout(TimeSpan.FromSeconds(2));

// Abort runaway recursion (0 is ignored and keeps the current limit; it does not mean "unlimited")
engine.SetMaxCallStackDepth(200);

// The native library must be built with an unwinding panic strategy for panics to be
// caught at the API boundary. With a plain `cargo build --release` (panic = "abort") any
// internal panic terminates the host process.
if (!MqEngine.IsPanicSafe)
    Console.Error.WriteLine("Warning: native mq_ffi aborts on panic.");
```

## Built-in Modules (v0.6+)

mq ships 15 standard modules embedded in the native binary. Load them with `LoadModule` (global scope) or `ImportModule` (namespaced) on an `MqEngine` instance — no file paths required.

```csharp
using var engine = new MqEngine();

// LoadModule puts functions in global scope
engine.LoadModule("json");
var result = engine.Eval("""
    nodes | map(fn(n): n | .code("json");) | filter(fn(x): !is_none(x);)
          | map(to_text) | first | json_parse | json_stringify
    """, markdown);

// ImportModule requires a namespace prefix
engine.ImportModule("semver");
var ok = engine.Eval(
    """semver::semver_satisfies("1.5.0", ">=1.0.0,<2.0.0")""",
    "ignored", InputFormat.Text);
// → ["true"]
```

### Available modules

| Module | Load name | Key functions |
|--------|-----------|---------------|
| **md** | `"md"` | Build Markdown nodes — `h()`, `code()`, `text()`, `strong()`, `em()`, `link()`, `image()`, `list()`, `table_row()`, `doc()` |
| **section** | `"section"` | Structure by headings — `sections()`, `section()`, `title_contains()`, `body()`, `toc()`, `collect()`, `split()`, `by_level()` |
| **json** | `"json"` | `json_parse()`, `json_stringify()`, `json_to_markdown_table()` |
| **yaml** | `"yaml"` | `yaml_parse()`, `yaml_stringify()`, `yaml_to_markdown_table()`, `to_frontmatter()` |
| **toml** | `"toml"` | `toml_parse()`, `toml_stringify()`, `toml_to_json()`, `toml_to_markdown_table()` |
| **csv** | `"csv"` | `csv_parse()`, `tsv_parse()`, `psv_parse()`, `csv_stringify()`, `csv_to_markdown_table()` |
| **xml** | `"xml"` | `xml_parse()`, `xml_stringify()`, `xml_to_markdown_table()` |
| **gron** | `"gron"` | `gron_parse()`, `gron_stringify()` — greppable JSON |
| **html** | `"html"` | `html_parse()`, `html_stringify()`, `html_find()`, `html_find_all()`, `html_select()`, `html_attr()`, `html_text()`, `html_to_json()` |
| **semver** | `"semver"` | `semver_parse()`, `semver_compare()`, `semver_gt/lt/eq/gte/lte()`, `semver_sort()`, `semver_bump_major/minor/patch()`, `semver_satisfies()` |
| **table** | `"table"` | Structured Markdown table manipulation — `tables()`, `add_row()`, `add_column()`, `filter_rows()`, `sort_rows()`, `to_csv()` |
| **fuzzy** | `"fuzzy"` | Fuzzy string matching — `levenshtein()`, `jaro()`, `jaro_winkler()`, `fuzzy_match()`, `fuzzy_filter()` |
| **cbor** | `"cbor"` | `cbor_parse()` (base64 or raw bytes), `cbor_stringify()` |
| **toon** | `"toon"` | TOON format — `toon_parse()`, `toon_stringify()` |
| **test** | `"test"` | Testing framework — `assert_eq()`, `assert_true()`, `run_tests()`, `test_case()` |

### Module examples

**Parse a JSON code block and reformat it:**

```csharp
using var engine = new MqEngine();
engine.LoadModule("json");

string markdown = """
    # Config

    ```json
    {"name":"acme","version":"1.0.0"}
    ```
    """;

// Pick out the JSON code block, parse it, then stringify. A plain `.code("json")` also yields
// `None` for every non-matching node (such as the heading), which json_parse rejects, so
// drop those first.
var result = engine.Eval(
    """
    nodes | map(fn(n): n | .code("json");) | filter(fn(x): !is_none(x);)
          | map(to_text) | first | json_parse | json_stringify
    """,
    markdown);
// result[0] → "{\"name\": \"acme\", \"version\": \"1.0.0\"}"
```

**Collect all headings as a table of contents:**

```csharp
using var engine = new MqEngine();
engine.LoadModule("section");

// Section functions need every document node as an array, so pipe through `nodes` first.
// (`sections(.)` on a single node throws an MqException since mq 0.10.2.)
var toc = engine.Eval("nodes | sections | toc", markdown);
// result → ["  - Introduction", "    - Background", "  - Usage", ...]
```

**Check if a version matches a range:**

```csharp
using var engine = new MqEngine();
engine.ImportModule("semver");

var result = engine.Eval(
    """semver::semver_satisfies("2.3.1", ">=2.0.0,<3.0.0")""",
    "ignored", InputFormat.Text);
// result[0] → "true"
```

**Build Markdown programmatically:**

```csharp
using var engine = new MqEngine();
engine.LoadModule("md");

var result = engine.Eval(
    """doc(h("Hello", 1), text("World"), code("let x = 1;", "rust"))""",
    "ignored", InputFormat.Text);
// result[0] → "# Hello\nWorld\n```rust\nlet x = 1;\n```"
```

### User-defined modules

Load `.mq` files from the file system with `SetSearchPaths`:

```csharp
using var engine = new MqEngine();
engine.SetSearchPaths(["/path/to/my/modules"]);

// Load myutils.mq — functions available in global scope
engine.LoadModule("myutils");

// Import myutils.mq — functions available as myutils::fn_name()
engine.ImportModule("myutils");
```

## Input Formats

| Format | Description |
|--------|-------------|
| `InputFormat.Markdown` | CommonMark / GFM Markdown (default) |
| `InputFormat.Mdx` | Markdown with JSX (MDX) |
| `InputFormat.Html` | HTML — auto-converted to Markdown before querying |
| `InputFormat.Text` | Plain text, split by lines |
| `InputFormat.Raw` | Raw string, no parsing: the whole input is one value (mq 0.10.1+) |
| `InputFormat.Null` | No input: the query runs against an empty value and the input is ignored (mq 0.10.1+) |

## Requirements

- .NET 8 or .NET 10
- Supported platforms: Windows x64/ARM64, Linux x64/ARM64, macOS x64/ARM64

## mq Query Language

MQNet wraps the [mq](https://github.com/harehare/mq) Rust library. For the full query language reference, see the [mq documentation](https://github.com/harehare/mq).

Some common queries:

```
.h          # all headings
.h(1)       # H1 headings only
.h(2)       # H2 headings only
.code       # all code blocks
.code("go") # code blocks with language "go"
.text       # paragraphs / text nodes
.link       # links
.image      # images
.list       # list items

# Combinators
.h | select(contains("API"))         # headings containing "API"
.h | map(ascii_downcase)             # lowercase all headings
.code | select(startswith("fn "))    # code blocks starting with "fn "

# Plain text (strip Markdown formatting)
.h | to_text                         # heading text without # markers
.h(1) | to_text                      # H1 text only, no formatting
```

## License

MIT — see [LICENSE](LICENSE).

This project wraps [mq](https://github.com/harehare/mq) by [harehare](https://github.com/harehare), which is also MIT licensed.
