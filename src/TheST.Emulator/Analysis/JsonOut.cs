using System.Globalization;
using System.Text;

namespace TheST.Emulator.Analysis;

/// <summary>
/// A tiny deterministic JSON writer: explicit key order, no timestamps, invariant number and string
/// formats. The CLI's envelope is always exactly one object out of this writer.
/// </summary>
public sealed class JsonOut
{
    readonly StringBuilder _builder = new();
    readonly Stack<Frame> _stack = new();

    sealed class Frame
    {
        public bool IsArray;
        public int Count;
    }

    void WriteKey(string? name)
    {
        if (name is not null)
        {
            Frame frame = _stack.Peek();
            if (frame.Count > 0)
            {
                _builder.Append(',');
            }

            AppendString(name);
            _builder.Append(':');
            frame.Count++;
            return;
        }

        if (_stack.Count > 0 && _stack.Peek().IsArray)
        {
            Frame frame = _stack.Peek();
            if (frame.Count > 0)
            {
                _builder.Append(',');
            }

            frame.Count++;
        }
    }

    Frame CurrentFrame => _stack.Count > 0 ? _stack.Peek() : new Frame();

    public JsonOut BeginObject(string? name = null)
    {
        WriteKey(name);
        _builder.Append('{');
        _stack.Push(new Frame());
        return this;
    }

    public JsonOut EndObject()
    {
        _stack.Pop();
        _builder.Append('}');
        return this;
    }

    public JsonOut BeginArray(string? name = null)
    {
        WriteKey(name);
        _builder.Append('[');
        _stack.Push(new Frame { IsArray = true });
        return this;
    }

    public JsonOut EndArray()
    {
        _stack.Pop();
        _builder.Append(']');
        return this;
    }

    public JsonOut Prop(string name, string value)
    {
        WriteKey(name);
        AppendString(value);
        return this;
    }

    public JsonOut Prop(string name, bool value)
    {
        WriteKey(name);
        _builder.Append(value ? "true" : "false");
        return this;
    }

    public JsonOut Prop(string name, int value)
    {
        WriteKey(name);
        _builder.Append(value.ToString(CultureInfo.InvariantCulture));
        return this;
    }

    public JsonOut Prop(string name, long value)
    {
        WriteKey(name);
        _builder.Append(value.ToString(CultureInfo.InvariantCulture));
        return this;
    }

    public JsonOut Prop(string name, uint value)
    {
        WriteKey(name);
        _builder.Append(value.ToString(CultureInfo.InvariantCulture));
        return this;
    }

    public JsonOut Prop(string name, double value)
    {
        WriteKey(name);
        _builder.Append(value.ToString("0.0000", CultureInfo.InvariantCulture));
        return this;
    }

    public JsonOut PropNull(string name)
    {
        WriteKey(name);
        _builder.Append("null");
        return this;
    }

    public JsonOut Value(string value)
    {
        WriteKey(null);
        AppendString(value);
        return this;
    }

    public JsonOut Value(int value)
    {
        WriteKey(null);
        _builder.Append(value.ToString(CultureInfo.InvariantCulture));
        return this;
    }

    public JsonOut Value(uint value)
    {
        WriteKey(null);
        _builder.Append(value.ToString(CultureInfo.InvariantCulture));
        return this;
    }

    public JsonOut Value(bool value)
    {
        WriteKey(null);
        _builder.Append(value ? "true" : "false");
        return this;
    }

    void AppendString(string value)
    {
        _builder.Append('"');
        foreach (char c in value)
        {
            switch (c)
            {
                case '"':
                    _builder.Append("\\\"");
                    break;
                case '\\':
                    _builder.Append("\\\\");
                    break;
                case '\n':
                    _builder.Append("\\n");
                    break;
                case '\r':
                    _builder.Append("\\r");
                    break;
                case '\t':
                    _builder.Append("\\t");
                    break;
                default:
                    if (c < 0x20)
                    {
                        _builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        _builder.Append(c);
                    }

                    break;
            }
        }

        _builder.Append('"');
    }

    public override string ToString() => _builder.ToString();
}
