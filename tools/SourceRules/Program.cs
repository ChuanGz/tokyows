using Microsoft.CodeAnalysis.CSharp;

return args.Length == 1 ? CheckSource(args[0]) : 2;

static int CheckSource(string root)
{
    string[] folders = ["src", "tests", "tools"];
    var failed = false;

    foreach (var folder in folders.Select(name => Path.Combine(root, name)).Where(Directory.Exists))
    {
        foreach (var file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories).Where(IsSource))
        {
            var syntax = CSharpSyntaxTree.ParseText(File.ReadAllText(file));
            foreach (var trivia in syntax.GetRoot().DescendantTrivia().Where(IsComment))
            {
                var line = trivia.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                var relative = Path.GetRelativePath(root, file);
                Console.Error.WriteLine($"{relative}:{line}: explain the decision in docs and clarify the code.");
                failed = true;
            }
        }
    }

    return failed ? 1 : 0;
}

static bool IsSource(string file) => !file.Split(Path.DirectorySeparatorChar)
    .Any(part => part is "bin" or "obj" or "node_modules" or "dist" or "coverage");

static bool IsComment(Microsoft.CodeAnalysis.SyntaxTrivia trivia) => trivia.Kind() is
    SyntaxKind.SingleLineCommentTrivia or SyntaxKind.MultiLineCommentTrivia
    or SyntaxKind.SingleLineDocumentationCommentTrivia or SyntaxKind.MultiLineDocumentationCommentTrivia;
