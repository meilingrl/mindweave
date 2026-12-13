using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Mindweave.Architecture.Tests;

/// <summary>
/// What more than one test class uses lives in a shared file, never in a test class (docs/design/testing.md, "Shared
/// steps"): a reader finds a shared step in <c>Support</c> or a <c>…Flow</c> file, not by knowing which test class owns
/// it. Read from the syntax of each test project, so <c>nameof</c> and documentation comments do not count.
/// </summary>
public class SharedStepTests
{
    [Fact]
    public void No_test_class_uses_what_another_test_class_holds()
    {
        var ct = TestContext.Current.CancellationToken;
        var tests = Path.Combine(Repository.Root(), "tests");
        var found = new List<string>();
        foreach (var project in Directory.EnumerateDirectories(tests).Order(StringComparer.Ordinal))
        {
            var files = Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories)
                .Where(SourceSyntax.IsSource)
                .Select(path => (Path: path, Root: CSharpSyntaxTree.ParseText(File.ReadAllText(path), new CSharpParseOptions(LanguageVersion.Preview), path, cancellationToken: ct).GetRoot(ct)))
                .ToList();
            var testClasses = files
                .SelectMany(f => f.Root.DescendantNodes().OfType<ClassDeclarationSyntax>())
                .Where(IsTestClass)
                .Select(c => c.Identifier.Text)
                .ToHashSet(StringComparer.Ordinal);
            foreach (var (path, root) in files)
            {
                foreach (var node in root.DescendantNodes())
                {
                    if (Holder(node) is { } holder && testClasses.Contains(holder) && !InNameof(node)
                        && !node.Ancestors().OfType<ClassDeclarationSyntax>().Any(c => c.Identifier.Text == holder))
                    {
                        var line = node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                        found.Add($"{Path.GetRelativePath(tests, path).Replace('\\', '/')}:{line}: {node}");
                    }
                }
            }
        }

        Assert.True(found.Count == 0, "Move these to a shared file (Support, a …Flow file or Mindweave.Testing):\n" + string.Join('\n', found));
    }

    /// <summary>A class with at least one test method: xUnit's and Avalonia's facts and theories.</summary>
    private static bool IsTestClass(ClassDeclarationSyntax type) =>
        type.Members.OfType<MethodDeclarationSyntax>()
            .SelectMany(m => m.AttributeLists.SelectMany(l => l.Attributes))
            .Any(a => a.Name.ToString() is var name && (name.EndsWith("Fact", StringComparison.Ordinal) || name.EndsWith("Theory", StringComparison.Ordinal)));

    /// <summary>The class a member is read through: <c>Holder.Member</c>, <c>Folder.Holder.Member</c>, or a <c>using static</c>.</summary>
    private static string? Holder(SyntaxNode node) => node switch
    {
        MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax name } => name.Identifier.Text,
        MemberAccessExpressionSyntax { Expression: MemberAccessExpressionSyntax inner } => inner.Name.Identifier.Text,
        QualifiedNameSyntax { Left: var left } => Rightmost(left),
        UsingDirectiveSyntax { StaticKeyword.RawKind: not 0, Name: { } name } => Rightmost(name),
        _ => null,
    };

    private static string? Rightmost(NameSyntax name) => name switch
    {
        SimpleNameSyntax simple => simple.Identifier.Text,
        QualifiedNameSyntax qualified => qualified.Right.Identifier.Text,
        _ => null,
    };

    private static bool InNameof(SyntaxNode node) =>
        node.Ancestors().OfType<InvocationExpressionSyntax>().Any(call => call.Expression is IdentifierNameSyntax { Identifier.Text: "nameof" });
}
