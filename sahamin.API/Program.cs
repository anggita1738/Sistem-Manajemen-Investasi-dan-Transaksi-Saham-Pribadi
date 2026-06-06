using sahamin.API.Models;
using sahamin.API.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddSingleton<UserStore>();

var sahaminConnectionString = builder.Configuration.GetConnectionString("Sahamin");
if (!string.IsNullOrWhiteSpace(sahaminConnectionString))
{
    builder.Services.AddSingleton<IPortfolioStore, MySqlPortfolioStore>();
}
else
{
    builder.Services.AddSingleton<IPortfolioStore, PortfolioStore>();
}
builder.Services.AddCors(options =>
{
    options.AddPolicy("Client", policy =>
    {
        policy.WithOrigins("https://localhost:7043", "http://localhost:5159", "http://127.0.0.1:5159", "https://127.0.0.1:7043")
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseCors("Client");

app.MapPost("/api/auth/register", (RegisterRequest request, UserStore users) =>
{
    if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
    {
        return Results.BadRequest(new ApiResponse<AuthPayload>(false, "Username and password are required.", null));
    }

    if (!users.TryRegister(request.Username, request.Password, out var error))
    {
        return Results.BadRequest(new ApiResponse<AuthPayload>(false, error, null));
    }

    return Results.Ok(new ApiResponse<AuthPayload>(true, "Register success.", new AuthPayload(request.Username.Trim())));
})
.WithName("Register")
.WithOpenApi();

app.MapPost("/api/auth/login", (LoginRequest request, UserStore users) =>
{
    if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
    {
        return Results.BadRequest(new ApiResponse<AuthPayload>(false, "Username and password are required.", null));
    }

    if (!users.TryValidateLogin(request.Username, request.Password, out var error))
    {
        return Results.BadRequest(new ApiResponse<AuthPayload>(false, error, null));
    }

    return Results.Ok(new ApiResponse<AuthPayload>(true, "Login success.", new AuthPayload(request.Username.Trim())));
})
.WithName("Login")
.WithOpenApi();

app.MapGet("/api/portfolio/summary/{username}", (string username, UserStore users, IPortfolioStore portfolio) =>
{
    if (!users.Exists(username))
    {
        return Results.NotFound(new ApiResponse<PortfolioSummary>(false, "User not found.", null));
    }

    var summary = portfolio.GetSummary(username);
    return Results.Ok(new ApiResponse<PortfolioSummary>(true, "Summary loaded.", summary));
})
.WithName("PortfolioSummary")
.WithOpenApi();

app.MapGet("/api/trades/{username}", (string username, UserStore users, IPortfolioStore portfolio) =>
{
    if (!users.Exists(username))
    {
        return Results.NotFound(new ApiResponse<List<TradeDto>>(false, "User not found.", null));
    }

    var trades = portfolio.GetTrades(username).ToList();
    return Results.Ok(new ApiResponse<List<TradeDto>>(true, "Trades loaded.", trades));
})
.WithName("GetTrades")
.WithOpenApi();

app.MapPost("/api/trades", (TradeRequest request, UserStore users, IPortfolioStore portfolio) =>
{
    if (!users.Exists(request.Username))
    {
        return Results.NotFound(new ApiResponse<TradeDto>(false, "User not found.", null));
    }

    if (!portfolio.TryAddTrade(request, out var error, out var trade))
    {
        return Results.BadRequest(new ApiResponse<TradeDto>(false, error, null));
    }

    return Results.Ok(new ApiResponse<TradeDto>(true, "Trade created.", trade));
})
.WithName("CreateTrade")
.WithOpenApi();

app.MapPut("/api/trades/{tradeId:int}", (int tradeId, TradeRequest request, UserStore users, IPortfolioStore portfolio) =>
{
    if (!users.Exists(request.Username))
    {
        return Results.NotFound(new ApiResponse<TradeDto>(false, "User not found.", null));
    }

    if (!portfolio.TryUpdateTrade(tradeId, request, out var error, out var trade))
    {
        return Results.BadRequest(new ApiResponse<TradeDto>(false, error, null));
    }

    return Results.Ok(new ApiResponse<TradeDto>(true, "Trade updated.", trade));
})
.WithName("UpdateTrade")
.WithOpenApi();

app.MapDelete("/api/trades/{tradeId:int}", (int tradeId, string username, UserStore users, IPortfolioStore portfolio) =>
{
    if (!users.Exists(username))
    {
        return Results.NotFound(new ApiResponse<string>(false, "User not found.", null));
    }

    if (!portfolio.TryDeleteTrade(tradeId, username, out var error))
    {
        return Results.BadRequest(new ApiResponse<string>(false, error, null));
    }

    return Results.Ok(new ApiResponse<string>(true, "Trade deleted.", "OK"));
})
.WithName("DeleteTrade")
.WithOpenApi();

app.MapGet("/", () =>
{
    const string html = """
    <!DOCTYPE html>
    <html lang="en">
    <head>
        <meta charset="utf-8" />
        <meta name="viewport" content="width=device-width, initial-scale=1" />
        <title>Sahamin API</title>
        <style>
            body { font-family: Arial, sans-serif; margin: 32px; color: #101318; }
            h1 { margin-bottom: 8px; }
            ul { padding-left: 18px; }
            a { color: #1f6feb; text-decoration: none; }
        </style>
    </head>
    <body>
        <h1>Sahamin API</h1>
        <p>Backend aktif. Gunakan endpoint berikut:</p>
        <ul>
            <li><a href=\"/swagger\">Swagger</a></li>
            <li>POST /api/auth/register</li>
            <li>POST /api/auth/login</li>
            <li>GET /api/portfolio/summary/{username}</li>
        </ul>
    </body>
    </html>
    """;

    return Results.Text(html, "text/html");
});

app.Run();
