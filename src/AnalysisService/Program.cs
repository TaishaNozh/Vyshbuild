using System.Collections.Concurrent;
using System.Net;

// File Analysis Service — только проверяет сдачи, хранит и отдаёт отчёты
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHttpClient("store", client =>
{
    client.BaseAddress = new Uri(builder.Configuration["StoreUrl"] ?? "http://localhost:5001");
    client.Timeout = TimeSpan.FromSeconds(10);
});

var app = builder.Build();

// отчёты хранятся в памяти
var reports = new ConcurrentDictionary<Guid, BuildReport>();

// проверить сдачу (забрать файл из Store => прогнать правила => сохранить отчёт)
app.MapPost("/reports", async (AnalyzeRequest request, IHttpClientFactory clients) =>
{
    var store = clients.CreateClient("store");
    SubmissionInfo submission;
    byte[] content;

    try
    {
        submission = (await store.GetFromJsonAsync<SubmissionInfo>($"/submissions/{request.SubmissionId}"))!;
        content = await store.GetByteArrayAsync($"/submissions/{request.SubmissionId}/file");
    }
    catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.NotFound)
    {
        return Results.NotFound(new ErrorResponse("Сдача не найдена"));
    }
    catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
    {
        return Results.Json(new ErrorResponse("Store недоступен — не удалось получить файл для проверки"),
            statusCode: 503);
    }

    var log = BuildChecker.Check(submission.FileName, content);
    var success = log.All(line => line.StartsWith("OK"));

    var report = new BuildReport(
        Guid.NewGuid(), submission.Id, submission.StudentName, submission.AssignmentId, submission.FileName,
        success ? "Success" : "Failed", success, log, DateTime.UtcNow);

    reports[report.Id] = report;
    return Results.Ok(report);
});

// один отчёт
app.MapGet("/reports/{id:guid}", (Guid id) =>
    reports.TryGetValue(id, out var report)
        ? Results.Ok(report)
        : Results.NotFound(new ErrorResponse("Отчёт не найден")));

// сводка по заданию (все отчёты и сколько собралось / не собралось)
app.MapGet("/assignments/{assignmentId}/reports", (string assignmentId) =>
{
    var list = reports.Values
        .Where(r => r.AssignmentId == assignmentId)
        .OrderBy(r => r.CreatedAt)
        .ToList();
    var succeeded = list.Count(r => r.Success);

    return Results.Ok(new AssignmentSummary(assignmentId, list.Count, succeeded, list.Count - succeeded, list));
});

app.Run();

/// запрос на проверку (какую сдачу проверить)
public sealed record AnalyzeRequest(Guid SubmissionId);

/// данные сдачи, которые Analysis получает от Store
public sealed record SubmissionInfo(Guid Id, string StudentName, string AssignmentId, string FileName);

/// build report — результат проверки одной сдачи
public sealed record BuildReport(
    Guid Id, Guid SubmissionId, string StudentName, string AssignmentId, string FileName,
    string Status, bool Success, List<string> Log, DateTime CreatedAt);

/// сводка по заданию для преподавателя
public sealed record AssignmentSummary(
    string AssignmentId, int Total, int Succeeded, int Failed, List<BuildReport> Reports);

public sealed record ErrorResponse(string Error);
