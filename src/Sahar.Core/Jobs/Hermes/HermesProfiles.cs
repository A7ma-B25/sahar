namespace Sahar.Core.Jobs.Hermes;

/// <summary>0.27 where her researcher lives (spec §3, §6, §7.1): Hermes' gateway on loopback and the two isolated profiles.
/// Each profile's key is sealed in her mind's box under <see cref="KeyName"/> (written only by the «هيرمز» page; never in chat,
/// logs or the door).</summary>
public static class HermesProfiles
{
    public static readonly Uri Gateway = new("http://127.0.0.1:8642");
    public const string Online = "sahar-research";
    public const string Local = "sahar-research-local";

    public static string Of(JobBrain brain) => brain == JobBrain.Local ? Local : Online;

    public static string KeyName(JobBrain brain) => brain == JobBrain.Local ? "hermes-key-local" : "hermes-key-online";

    /// <summary>Task 18 ruling 2: Hermes is set up once a profile key was saved (either box name is in her mind's box).
    /// A box that cannot list its names says no.</summary>
    public static bool SetUp(Sahar.Core.Mind.Memory.ISecretBox box)
    {
        var names = box.Names();
        return names.Contains(KeyName(JobBrain.Online)) || names.Contains(KeyName(JobBrain.Local));
    }
}
