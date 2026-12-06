using System.Collections.Concurrent;
using Microsoft.AspNetCore.Mvc;

// File Storing Service — только хранит сдачи и отдаёт файлы (про проверку ничего не знает)
var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// файлы лежат на диске во временной папке (туда всегда можно писать и в контейнере, и локально), метаданные сдач — в памяти
var filesFolder = Path.Combine(Path.GetTempPath(), "vyshbuild-files");
Directory.CreateDirectory(filesFolder);
var submissions = new ConcurrentDictionary<Guid, Submission>();

// сохранить сдачу (кто, какое задание, файл)
app.MapPost("/submissions", async (
    [FromForm] string studentName,
    [FromForm] string assignmentId,
    IFormFile file) =>
{
    var submission = new Submission(
        Guid.NewGuid(), studentName, assignmentId, file.FileName, file.Length, DateTime.UtcNow);

    await using (var stream = File.Create(Path.Combine(filesFolder, submission.Id.ToString())))
        await file.CopyToAsync(stream);

    submissions[submission.Id] = submission;
    return Results.Ok(submission);
}).DisableAntiforgery();

// метаданные сдачи
app.MapGet("/submissions/{id:guid}", (Guid id) =>
    submissions.TryGetValue(id, out var submission)
        ? Results.Ok(submission)
        : Results.NotFound(new ErrorResponse("Сдача не найдена")));

// файл сдачи
app.MapGet("/submissions/{id:guid}/file", (Guid id) =>
    submissions.TryGetValue(id, out var submission)
        ? Results.File(Path.Combine(filesFolder, id.ToString()), "application/octet-stream", submission.FileName)
        : Results.NotFound(new ErrorResponse("Сдача не найдена")));

app.Run();

/// сдача (кто, когда, по какому заданию прислал файл)
public sealed record Submission(
    Guid Id, string StudentName, string AssignmentId, string FileName, long FileSize, DateTime SubmittedAt);

public sealed record ErrorResponse(string Error);
