namespace DayByDay.Assistant.Business.OpenAi.Storage;

// Where one user's OpenAI documents live: the owner's private files, or a member's encrypted row. Each name holds
// one JSON document, and a failed read or write answers openai_storage_unavailable (503).
internal interface IOpenAiStore
{
    T? Read<T>(string name)
        where T : class;

    void Write<T>(string name, T value);
}
