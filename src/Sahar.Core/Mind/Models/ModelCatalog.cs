using Sahar.Core.Mind.Runtime;

namespace Sahar.Core.Mind.Models;

/// <summary>
/// The recommended models (spec §4.2 + owner answer: Gemma 4 E4B default, Jais 3 the challenger, a small fallback),
/// each pinned to a Hugging Face commit and the file's LFS SHA-256 (read from the HF API, 2026-11-13).
/// </summary>
public static class ModelCatalog
{
    public const string DefaultId = "gemma-4-e4b-q4km";

    /// <summary>0.18: the big local brain (Qwen3.6-35B-A3B MoE, ggml-org's official GGUF, HF API 2026-11-28). Never the
    /// default: the Mind switches to it once when it finds the file he downloaded (<see cref="BigFinder"/>).</summary>
    public const string BigId = "qwen3.6-35b-a3b-q4km";

    public static IReadOnlyList<ModelEntry> Recommended { get; } =
    [
        Pin(DefaultId, "Gemma 4 E4B", "default", "unsloth/gemma-4-E4B-it-GGUF", "bfc15c382204943c3a8fff0c750b94ae2364d7a3",
            "gemma-4-E4B-it-Q4_K_M.gguf", 4_977_171_584, "85a896a047553e842f25297ee5b031d64ff30147d9c4af17b1e4b394cd1fab87", "Q4_K_M"),
        Pin("jais-3-7b-q4km", "Jais 3 · 7B", "challenger", "IFM/Jais-3-7B-GGUF", "e171351744258b67bb6eb445e76d9d122bf542c0",
            "Jais-3-7B-Q4_K_M.gguf", 5_592_226_016, "a8caa7fecf38d064f216f66d3d59641c1fbefdca9756af0703f4a872ab852eeb", "Q4_K_M"),
        Pin("gemma-4-e2b-q4km", "Gemma 4 E2B", "light", "unsloth/gemma-4-E2B-it-GGUF", "0314792d7f1f7e229411f620751375812bb9faf2",
            "gemma-4-E2B-it-Q4_K_M.gguf", 3_106_738_272, "740185b21d22ceb83a11c3aa62ad5842ef32c70f6096d756bbee85a1e4ec34b8", "Q4_K_M"),
        Pin("gemma-4-e4b-q5km", "Gemma 4 E4B · Q5", "gpu8", "unsloth/gemma-4-E4B-it-GGUF", "bfc15c382204943c3a8fff0c750b94ae2364d7a3",
            "gemma-4-E4B-it-Q5_K_M.gguf", 5_481_798_784, "a5d6e634db151368d2caa4270fd32ab604d96c2d1291950586989f46d8e17d36", "Q5_K_M"),
        Pin("jais-3-3.7b-q4km", "Jais 3 · 3.7B", "light-challenger", "IFM/Jais-3-3.7B-GGUF", "dbdeb53ba90fc21a20b39e35564dcad2e8f3955a",
            "Jais-3-3.7B-Q4_K_M.gguf", 3_156_606_176, "d2039e169049f0646f79bc27aec82ffc0842ff9af1bf75bfc16628929636e09a", "Q4_K_M"),
        Pin(BigId, "Qwen 3.6 · 35B A3B", "big", "ggml-org/Qwen3.6-35B-A3B-GGUF", "52f9f9b8052fb9c8b69bba4a95eda0f319ac3d2a",
            "Qwen3.6-35B-A3B-Q4_K_M.gguf", 20_542_732_576, "f4ffe03c9139e6a905a5d346f77d9fabdd179367c3280dfd005d1e75ca5ed8c8", "Q4_K_M"),
    ];

    /// <summary>The tiny CI model (plan Ruling 4): never offered on the page.</summary>
    public static ModelEntry CiTiny { get; } = Pin("ci-gemma-3-270m-q8", "Gemma 3 270M (CI)", "ci", "ggml-org/gemma-3-270m-it-GGUF",
        "e7647be17ae1108f2f605ed061ca0608b171afff", "gemma-3-270m-it-Q8_0.gguf", 291_545_600,
        "0ef57d2c838458a1952664260dcba38e5bdda37494f3af732f06e4add24068e3", "Q8_0", license: "Gemma");

    /// <summary>0.24 Mark I-b her eyes: Gemma 4 E4B's official vision projector, from the same repo and commit as her
    /// model (HF API 2026-11-30; its header says <c>clip.vision.projector_type = gemma4v</c>, which llama.cpp b12207
    /// reads). Downloaded on first use when he turns «عيوني» on, checked against this SHA-256.</summary>
    public static ProjectorPin Projector { get; } = new("gemma-4-e4b-mmproj-f16", "unsloth/gemma-4-E4B-it-GGUF",
        "bfc15c382204943c3a8fff0c750b94ae2364d7a3", "mmproj-F16.gguf", 990_372_672, "ddf46c21d7078e95338cfc22306b19b276a29a5ad089023449dd54d4b6170a51");

    public static Uri ProjectorUrl() => PinUrl(Projector);

    /// <summary>0.28: finds what she studied by meaning (Apache-2.0, 100+ languages, 1024-dimensional vectors; HF API
    /// 2026-11-30). Downloaded the first time she studies something, announced with its size, checked against this SHA-256.</summary>
    public static ProjectorPin Embedding { get; } = new("qwen3-embedding-0.6b-q8", "Qwen/Qwen3-Embedding-0.6B-GGUF",
        "370f27d7550e0def9b39c1f16d3fbaa13aa67728", "Qwen3-Embedding-0.6B-Q8_0.gguf", 639_150_592, "06507c7b42688469c4e7298b0a1e16deff06caf291cf0a5b278c308249c3e439");

    public static Uri PinUrl(ProjectorPin p) => new($"https://huggingface.co/{p.Repo}/resolve/{p.Commit}/{Uri.EscapeDataString(p.File)}");

    /// <summary>The projector belongs to Gemma 4 E4B (both of her pinned quants); any other brain has no eyes.</summary>
    public static bool ProjectorFits(string? modelId) => modelId is "gemma-4-e4b-q4km" or "gemma-4-e4b-q5km";

    public static ModelEntry? Find(string id) => Recommended.FirstOrDefault(m => m.Id == id) ?? (id == CiTiny.Id ? CiTiny : null);

    /// <summary>The pinned download address: <c>huggingface.co/&lt;repo&gt;/resolve/&lt;commit&gt;/&lt;file&gt;</c>.</summary>
    public static Uri Url(ModelEntry m) => new($"https://huggingface.co/{m.Repo}/resolve/{m.Commit}/{Uri.EscapeDataString(m.File!)}");

    private static ModelEntry Pin(string id, string name, string role, string repo, string commit, string file, long bytes, string sha,
        string quant, string license = "Apache-2.0") =>
        new(id, name, ModelOrigin.Recommended, role, bytes, sha, repo, commit, file, Quant: quant, License: license);
}

/// <summary>0.24: a pinned file that is not a model of its own (her eyes' projector).</summary>
public sealed record ProjectorPin(string Id, string Repo, string Commit, string File, long Bytes, string Sha256);
