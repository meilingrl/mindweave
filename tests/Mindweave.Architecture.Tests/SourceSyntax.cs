using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Mindweave.Architecture.Tests;

/// <summary>What the tests that read the source share: which files count, which tokens are text, and where a token sits.</summary>
internal static partial class SourceSyntax
{
    /// <summary>A file of the source, not of a build's output.</summary>
    public static bool IsSource(string path) =>
        !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
        && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal);

    /// <summary>
    /// A literal text token: string and character literals and the text parts of interpolated strings.
    /// </summary>
    public static bool IsText(SyntaxToken token) =>
        token.IsKind(SyntaxKind.StringLiteralToken) || token.IsKind(SyntaxKind.InterpolatedStringTextToken)
        || token.IsKind(SyntaxKind.CharacterLiteralToken)
        || token.IsKind(SyntaxKind.SingleLineRawStringLiteralToken)
        || token.IsKind(SyntaxKind.MultiLineRawStringLiteralToken);

    /// <summary>The name of the member a literal sits in: a method, property, field, constructor or the like.</summary>
    public static string MemberOf(SyntaxToken token)
    {
        foreach (var node in token.Parent!.Ancestors())
        {
            switch (node)
            {
                case MethodDeclarationSyntax method:
                    return method.Identifier.Text;
                case PropertyDeclarationSyntax property:
                    return property.Identifier.Text;
                case FieldDeclarationSyntax field:
                    return field.Declaration.Variables[0].Identifier.Text;
                case ConstructorDeclarationSyntax constructor:
                    return constructor.Identifier.Text;
                case LocalFunctionStatementSyntax:
                    continue;
                case BaseTypeDeclarationSyntax type:
                    return type.Identifier.Text;
            }
        }

        return "(file)";
    }

    /// <summary>Chinese characters and full-width punctuation.</summary>
    [GeneratedRegex(@"[　-〿㐀-䶿一-鿿＀-￯]")]
    public static partial Regex Chinese();
}
