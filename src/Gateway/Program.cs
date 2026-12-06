using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

// API Gateway — единая точка входа для клиента своих данных не хранит, только синхронно вызывает Store и Analysis и проводит сценарий сохранить => проверить
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHttpClient("store", client =>
{
    client.BaseAddress = new Uri(builder.Configuration["StoreUrl"] ?? "http://localhost:5001");
    client.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddHttpClient("analysis", client =>
{
    client.BaseAddress = new Uri(builder.Configuration["AnalysisUrl"] ?? "http://localhost:5002");
    client.Timeout = TimeSpan.FromSeconds(30);
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();

// сдать работу (Gateway => Store (сохранить) => Analysis (проверить) => ответ клиенту)
app.MapPost("/submissions", async (
    [FromForm] string studentName,
    [FromForm] string assignmentId,
    IFormFile file,
    IHttpClientFactory clients) =>
{
    // 1 Store (сохранить сдачу и файл)
    using var form = new MultipartFormDataContent();
    form.Add(new StringContent(studentName), "studentName");
    form.Add(new StringContent(assignmentId), "assignmentId");
    form.Add(new StreamContent(file.OpenReadStream()), "file", file.FileName);

    var storeResponse = await TrySend(() => clients.CreateClient("store").PostAsync("/submissions", form));
    if (storeResponse is null)
        return Unavailable("Store недоступен — работа не сохранена, попробуйте позже");
    if (!storeResponse.IsSuccessStatusCode)
        return await Forward(storeResponse);

    var submission = await storeResponse.Content.ReadFromJsonAsync<JsonElement>();
    var submissionId = submission.GetProperty("id").GetGuid();

    // 2 Analysis (сразу проверить сохранённую сдачу)
    var analysisResponse = await TrySend(() =>
        clients.CreateClient("analysis").PostAsJsonAsync("/reports", new { submissionId }));
    if (analysisResponse is null)
        return Unavailable($"Работа сохранена (id {submissionId}), но Analysis недоступен — проверка не выполнена");
    if (!analysisResponse.IsSuccessStatusCode)
        return await Forward(analysisResponse);

    // 3 ответ клиенту (сдача + отчёт)
    var report = await analysisResponse.Content.ReadFromJsonAsync<JsonElement>();
    return Results.Ok(new { submission, report });
}).DisableAntiforgery();

// один отчёт
app.MapGet("/reports/{id:guid}", async (Guid id, IHttpClientFactory clients) =>
{
    var response = await TrySend(() => clients.CreateClient("analysis").GetAsync($"/reports/{id}"));
    return response is null ? Unavailable("Analysis недоступен, попробуйте позже") : await Forward(response);
});

// сводка по заданию (JSON)
app.MapGet("/assignments/{assignmentId}/reports", async (string assignmentId, IHttpClientFactory clients) =>
{
    var response = await TrySend(() => clients.CreateClient("analysis").GetAsync($"/assignments/{assignmentId}/reports"));
    return response is null ? Unavailable("Analysis недоступен, попробуйте позже") : await Forward(response);
});

// сводка по заданию (HTML-страница с карточками билдов)
app.MapGet("/assignments/{assignmentId}/reports/view", async (string assignmentId, IHttpClientFactory clients) =>
{
    var response = await TrySend(() => clients.CreateClient("analysis").GetAsync($"/assignments/{assignmentId}/reports"));
    if (response is null)
        return Unavailable("Analysis недоступен, попробуйте позже");

    var summary = await response.Content.ReadFromJsonAsync<JsonElement>();
    return Results.Content(ReportView.Render(summary), "text/html; charset=utf-8");
});

app.Run();

// отправить запрос в сервис
// null — сервис не ответил (упал, не запущен, таймаут)
static async Task<HttpResponseMessage?> TrySend(Func<Task<HttpResponseMessage>> send)
{
    try
    {
        return await send();
    }
    catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
    {
        return null;
    }
}

// вернуть клиенту ответ сервиса
static async Task<IResult> Forward(HttpResponseMessage response) =>
    Results.Content(await response.Content.ReadAsStringAsync(), "application/json", statusCode: (int)response.StatusCode);

static IResult Unavailable(string message) =>
    Results.Json(new ErrorResponse(message), statusCode: 503);

public sealed record ErrorResponse(string Error);
