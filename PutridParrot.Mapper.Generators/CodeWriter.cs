using System.Text;

namespace PutridParrot.Mapper.Generators;

internal sealed class CodeWriter
{
    private readonly StringBuilder _builder = new();
    private int _indent;

    public CodeWriter(int indent = 0) => _indent = indent;

    public int CurrentIndent => _indent;

    public CodeWriter Line(string text = "")
    {
        if (text.Length > 0)
            _builder.Append(' ', _indent * 4);
        _builder.Append(text).Append('\n');
        return this;
    }

    public CodeWriter Open()
    {
        Line("{");
        _indent++;
        return this;
    }

    public CodeWriter Close(string suffix = "")
    {
        _indent--;
        return Line("}" + suffix);
    }

    public void Indent() => _indent++;

    public void Outdent() => _indent--;

    /// <summary>Appends another writer's output verbatim (it should have been created at the current indent).</summary>
    public void Append(CodeWriter other) => _builder.Append(other._builder);

    public override string ToString() => _builder.ToString();
}
