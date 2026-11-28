namespace Sahar.Core.Mind.Tools;

/// <summary>0.19 review: Groq's speech says «out for today» once; voice.make is then not offered until the next day.</summary>
public sealed class VoiceQuota
{
    private DateOnly? _out;
    public bool Out(DateOnly today) => _out == today;
    public void MarkOut(DateOnly today) => _out = today;
}
