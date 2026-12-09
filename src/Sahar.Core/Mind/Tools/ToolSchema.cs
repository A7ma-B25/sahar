using System.Text.Json;

namespace Sahar.Core.Mind.Tools;

/// <summary>2ج: a tool as an OpenAI function (<c>{"type":"function","function":{name, description, parameters}}</c>), its
/// parameters' JSON schema built from the same <see cref="ArgSpec"/> the registry re-validates against.</summary>
public static class ToolSchema
{
    /// <summary>Her tool's name as providers take it (<c>^[A-Za-z0-9_-]{1,64}$</c>): «.» becomes «__», anything else
    /// outside the set «_». A call coming back is matched against the offered tools' wire names.</summary>
    public static string Wire(string name)
    {
        var s = new System.Text.StringBuilder(name.Length + 4);
        foreach (var c in name)
            if (c == '.') s.Append("__");
            else s.Append(char.IsAsciiLetterOrDigit(c) || c is '_' or '-' ? c : '_');
        return s.Length > 64 ? s.ToString(0, 64) : s.ToString();
    }

    public static void Write(Utf8JsonWriter w, ToolSpec spec)
    {
        w.WriteStartObject();
        w.WriteString("type", "function");
        w.WriteStartObject("function");
        w.WriteString("name", Wire(spec.Name));
        w.WriteString("description", spec.DescriptionAr);
        w.WriteStartObject("parameters");
        w.WriteString("type", "object");
        w.WriteStartObject("properties");
        foreach (var a in spec.Args)
        {
            w.WriteStartObject(a.Name);
            switch (a.Type)
            {
                case ArgType.Int:
                    w.WriteString("type", "integer");
                    if (a.Min is { } min) w.WriteNumber("minimum", min);
                    if (a.Max is { } max) w.WriteNumber("maximum", max);
                    break;
                case ArgType.Bool:
                    w.WriteString("type", "boolean");
                    break;
                case ArgType.Enum:
                    w.WriteString("type", "string");
                    w.WriteStartArray("enum");
                    foreach (var v in a.Values ?? []) w.WriteStringValue(v);
                    w.WriteEndArray();
                    break;
                default:   // String, Time
                    w.WriteString("type", "string");
                    if (a.MaxLength is { } len) w.WriteNumber("maxLength", len);
                    break;
            }
            w.WriteEndObject();
        }
        w.WriteEndObject();
        w.WriteStartArray("required");
        foreach (var a in spec.Args.Where(a => a.Required)) w.WriteStringValue(a.Name);
        w.WriteEndArray();
        w.WriteBoolean("additionalProperties", false);
        w.WriteEndObject();
        w.WriteEndObject();
        w.WriteEndObject();
    }
}
