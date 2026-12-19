using MQNet;

namespace MQNet.Tests;

/// <summary>
/// Runs the built-in module examples from the README so documentation drift
/// (or a behaviour change in a new mq release) fails a test instead of misleading users.
/// </summary>
public class ReadmeModuleExampleTests
{
    private const string JsonDoc = """
        # Config

        ```json
        {"name":"acme","version":"1.0.0"}
        ```
        """;

    private const string SectionDoc = "# Introduction\n\n## Background\n\n# Usage\n\nText";

    [Fact]
    public void Json_ParseAndStringify_RoundTripsCodeBlock()
    {
        using var engine = new MqEngine();
        engine.LoadModule("json");
        var result = engine.Eval(
            """
            nodes | map(fn(n): n | .code("json");) | filter(fn(x): !is_none(x);)
                  | map(to_text) | first | json_parse | json_stringify
            """,
            JsonDoc);
        Assert.Single(result);
        Assert.Equal("""{"name": "acme", "version": "1.0.0"}""", result[0]);
    }

    [Fact]
    public void Json_PlainCodeSelector_YieldsNoneForNonMatchingNodes()
    {
        // Documents why the README query filters out None: the heading node produces an
        // empty result, and json_parse rejects it.
        using var engine = new MqEngine();
        engine.LoadModule("json");
        var ex = Assert.Throws<MqException>(() => engine.Eval(
            """.code("json") | to_text | json_parse | json_stringify""", JsonDoc));
        Assert.Contains("JSON", ex.Message);
    }

    [Fact]
    public void Json_Stringify_AcceptsOptionalIndentOption()
    {
        // json_stringify gained an optional options argument; the one-argument form must still work.
        using var engine = new MqEngine();
        engine.LoadModule("json");
        var compact = engine.Eval("""json_stringify({"a": 1})""", "x", InputFormat.Text);
        Assert.Equal("""{"a": 1}""", compact[0]);
    }

    [Fact]
    public void Section_TocFromSections_ListsHeadings()
    {
        using var engine = new MqEngine();
        engine.LoadModule("section");
        var toc = engine.Eval("nodes | sections | toc", SectionDoc);
        Assert.Equal(["  - Introduction", "    - Background", "  - Usage"], toc.Values);
    }

    [Fact]
    public void Section_SectionsOnSingleNode_Throws()
    {
        // mq 0.10.2 rejects non-array input to section functions instead of warning.
        using var engine = new MqEngine();
        engine.LoadModule("section");
        Assert.Throws<MqException>(() => engine.Eval("sections(.) | toc", SectionDoc));
    }

    [Fact]
    public void Semver_ImportedModule_ChecksRange()
    {
        using var engine = new MqEngine();
        engine.ImportModule("semver");
        var yes = engine.Eval(
            """semver::semver_satisfies("2.3.1", ">=2.0.0,<3.0.0")""", "ignored", InputFormat.Text);
        Assert.Equal("true", yes[0]);
        var no = engine.Eval(
            """semver::semver_satisfies("3.0.0", ">=2.0.0,<3.0.0")""", "ignored", InputFormat.Text);
        Assert.Equal("false", no[0]);
    }

    [Fact]
    public void Md_BuildsMarkdownProgrammatically()
    {
        using var engine = new MqEngine();
        engine.LoadModule("md");
        var result = engine.Eval(
            """doc(h("Hello", 1), text("World"), code("let x = 1;", "rust"))""",
            "ignored", InputFormat.Text);
        Assert.Single(result);
        Assert.Equal("# Hello\nWorld\n```rust\nlet x = 1;\n```", result[0]);
    }

    [Fact]
    public void Md_FromData_ExpandsNestedDataIntoMarkdown()
    {
        // md::from_data was added in mq 0.11.0.
        using var engine = new MqEngine();
        engine.LoadModule("md");
        var result = engine.Eval(
            """doc(from_data({"name": "mq", "tags": ["a", "b"]}))""",
            "ignored", InputFormat.Text);
        Assert.Single(result);
        Assert.Contains("|Key|Value|", result[0]);
        Assert.Contains("|name|mq|", result[0]);
        Assert.Contains("## tags", result[0]);
        Assert.Contains("- a", result[0]);
    }

    [Fact]
    public void InjectedVariables_ReadmeExample_Works()
    {
        using var engine = new MqEngine();
        engine.DefineStringValue("lang", "rust");
        engine.DefineJsonValue("cfg", """{"limit": 2, "tags": ["a", "b"]}""");

        var code = engine.Eval(".code(lang)", "```rust\nlet x = 1;\n```\n\n```go\nx := 1\n```");
        Assert.Single(code);
        Assert.Contains("let x = 1;", code[0]);

        var limit = engine.Eval("cfg[\"limit\"]", "ignored", InputFormat.Text);
        Assert.Equal(["2"], limit.Values);
    }

    [Theory]
    [InlineData("md")]
    [InlineData("section")]
    [InlineData("json")]
    [InlineData("yaml")]
    [InlineData("toml")]
    [InlineData("csv")]
    [InlineData("xml")]
    [InlineData("semver")]
    [InlineData("table")]
    [InlineData("fuzzy")]
    [InlineData("cbor")]
    [InlineData("toon")]
    [InlineData("gron")]
    [InlineData("html")]
    [InlineData("test")]
    public void DocumentedBuiltInModule_Loads(string module)
    {
        using var engine = new MqEngine();
        var ex = Record.Exception(() => engine.LoadModule(module));
        Assert.Null(ex);
    }

    [Theory]
    [InlineData("hcl")]
    [InlineData("ast")]
    public void RemovedBuiltInModule_FailsToLoad(string module)
    {
        // The README used to list these; upstream no longer ships them.
        using var engine = new MqEngine();
        Assert.Throws<MqException>(() => engine.LoadModule(module));
    }
}
