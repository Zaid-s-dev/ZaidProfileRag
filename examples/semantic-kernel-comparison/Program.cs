using SemanticKernelComparison;

if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OPENAI_API_KEY")))
{
    Console.Error.WriteLine("Set OPENAI_API_KEY before running this example.");
    return 1;
}

var first = await SemanticKernelRagChat.GetChatAnswerAsync("Who is Zaid?");
Console.WriteLine($"FIRST: ConversationId={first.ConversationId}, Answer={first.Answer}");

var followUp = await SemanticKernelRagChat.GetChatAnswerAsync(
    "What technologies does he use?",
    conversationId: first.ConversationId);
Console.WriteLine($"FOLLOW_UP: ConversationId={followUp.ConversationId}, Answer={followUp.Answer}");

return 0;
