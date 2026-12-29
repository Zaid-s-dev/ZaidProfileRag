namespace ZaidProfileRag.Constants;

public static class ProfileLexicon
{
    public static readonly HashSet<string> SkillTerms = new(StringComparer.OrdinalIgnoreCase)
    {
        "c#", "csharp", "javascript", "typescript", "python", "sql", "html", "css",
        ".net", "dotnet", "net", "asp.net", "aspnet", "fastapi", "node", "nodejs", "node.js",
        "angular", "blazor", "postgresql", "postgres", "sql server", "mongodb", "mongo",
        "rl engineer", "reinforcement learning", "mcp", "model context protocol", "gunicorn", "celery", "playwright",
        "llm", "llms", "rlhf", "openai", "stripe", "jwt", "websocket", "websockets", "socket.io",
        "microservices", "rest", "api", "apis", "azure", "gcp", "google cloud", "google cloud platform",
        "docker", "git", "ci/cd", "cicd", "daily.co", "loopback", "rag", "embedding", "embeddings",
        "prompt engineering", "code evaluation", "agent evaluation", "benchmark", "benchmarks", "verifier", "verifiers",
        "claude", "claude api", "langchain", "langgraph", "ambient agents", "umbraco", "toptal", "upwork",
        "pseb", "freelancer", "freelancer registration", "registration", "solid", "bm25", "design patterns"
    };

    public static readonly HashSet<string> ProjectTerms = new(StringComparer.OrdinalIgnoreCase)
    {
        "turing", "vetto", "vetto inc", "meshlogix", "mandoob", "mandoob tuwaiq", "tuwaiq", "myfocustime", "my focus time",
        "focus time", "my happy street",
        "platformcore", "auto smarttech", "best of pk", "spectam", "zikusuka", "zikusuka basta",
        "terminal bench", "ui gyms", "ui gym", "zid", "salla", "vision-language", "agent-training", "agent evaluation", "code evaluation", "virtual university",
        "toptal", "upwork", "peopleperhour", "people per hour", "feedback", "testimonial", "testimonials", "client feedback", "reviews",
        "pseb", "pakistan software export board", "freelancer registration",
        "benchmark", "benchmarks", "verifier", "verifiers", "automated verifier"
    };

    public static readonly string[] TopicSignals =
    [
        "experience", "expertise", "skill", "skills", "know", "use", "work with", "work on",
        "worked on", "kind of work", "background in", "proficient", "project", "projects",
        "role", "job", "company", "employer", "built", "shipped", "led", "currently"
    ];

    public static readonly string[] HiringSignals =
    [
        "hourly rate", "hour rate", "rate", "rates", "pricing", "price", "fee", "fees",
        "cost", "charge", "charges", "salary", "compensation", "available", "availability",
        "hire", "hiring", "freelance", "contract rate", "day rate", "retain"
    ];

    public static string FormatSkillLabel(string skill) => skill.ToLowerInvariant() switch
    {
        "c#" or "csharp" => "C#",
        ".net" or "dotnet" or "net" => ".NET",
        "asp.net" or "aspnet" => "ASP.NET",
        "nodejs" or "node.js" or "node" => "Node.js",
        "postgresql" or "postgres" => "PostgreSQL",
        "mongodb" or "mongo" => "MongoDB",
        "llm" or "llms" => "LLM",
        "rlhf" => "RLHF",
        "mcp" or "model context protocol" => "Model Context Protocol (MCP) connectors",
        "rl engineer" or "reinforcement learning" => "reinforcement learning (RL) environments",
        "fastapi" => "FastAPI",
        "javascript" => "JavaScript",
        "typescript" => "TypeScript",
        "python" => "Python",
        "angular" => "Angular",
        "blazor" => "Blazor",
        "sql" => "SQL",
        "api" or "apis" => "APIs",
        "ci/cd" or "cicd" => "CI/CD",
        "gcp" => "Google Cloud Platform (GCP)",
        "claude api" => "Claude API",
        "code evaluation" => "code evaluation",
        "toptal" => "Toptal",
        "upwork" => "Upwork",
        "pseb" => "PSEB",
        "freelancer registration" => "freelancer registration",
        "solid" => "SOLID",
        "design patterns" => "design patterns",
        _ => char.ToUpper(skill[0]) + skill[1..]
    };
}
