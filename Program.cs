using GetToKnowZaid.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSingleton<AboutService>();

var app = builder.Build();
app.UseStaticFiles();
app.MapControllers();

app.Run();