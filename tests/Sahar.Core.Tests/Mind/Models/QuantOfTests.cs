using Sahar.Core.Mind.Models;

namespace Sahar.Core.Tests.Mind.Models;

/// <summary>Audit 2026-12-12: the quant is the file name's quant token, never a word of the model's name that starts with Q.</summary>
public class QuantOfTests
{
    [Theory]
    [InlineData("Qwen_Qwen3.5-9B-Q4_K_M.gguf", "Q4_K_M")]
    [InlineData("gemma-4-e2b-it-Q8_0.gguf", "Q8_0")]
    [InlineData("model-IQ4_XS.gguf", "IQ4_XS")]
    [InlineData("tiny.F16.gguf", "F16")]
    [InlineData("tiny-bf16.gguf", "BF16")]
    [InlineData("Qwen_Qwen3.5.gguf", "")]
    [InlineData("Qwen3-4B.gguf", "")]
    [InlineData("my-model.gguf", "")]
    public void QuantOf_ReadsOnlyAQuantToken(string file, string quant) => Assert.Equal(quant, ModelRegistry.QuantOf(file));
}
