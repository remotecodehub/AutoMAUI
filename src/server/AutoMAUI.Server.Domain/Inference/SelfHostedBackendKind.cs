namespace AutoMAUI.Server.Domain.Inference;

/// <summary>
/// Identifies the OpenAI-compatible self-hosted inference backend server family.
/// </summary>
public enum SelfHostedBackendKind
{
    /// <summary>Generic OpenAI-compatible HTTP inference server.</summary>
    OpenAiCompatible = 0,

    /// <summary>llama.cpp HTTP server (<c>llama-server</c>).</summary>
    LlamaCpp = 1,

    /// <summary>vLLM OpenAI-compatible API server.</summary>
    Vllm = 2,

    /// <summary>LM Studio local/LAN OpenAI-compatible server.</summary>
    LmStudio = 3,

    /// <summary>Ollama server exposing its OpenAI-compatible API (<c>/v1</c>).</summary>
    Ollama = 4
}
