using System.Net;
using System.Text;
using System.Text.Json;

/// визуализация сводки по заданию (HTML-страница, на каждую сдачу — зелёная или красная карточка)
public static class ReportView
{
    public static string Render(JsonElement summary)
    {
        var html = new StringBuilder();

        html.Append("<html><head><meta charset=\"utf-8\"><style>")
            .Append("body{font-family:sans-serif;margin:24px}")
            .Append(".card{border-left:8px solid;padding:8px 16px;margin:12px 0;background:#f6f6f6}")
            .Append(".ok{border-color:green}.fail{border-color:red}")
            .Append("</style></head><body>");

        html.Append($"<h1>Задание {Encode(summary.GetProperty("assignmentId").GetString())}</h1>")
            .Append($"<p>Всего: {summary.GetProperty("total")}, ")
            .Append($"собралось: {summary.GetProperty("succeeded")}, ")
            .Append($"не собралось: {summary.GetProperty("failed")}</p>");

        foreach (var report in summary.GetProperty("reports").EnumerateArray())
        {
            var success = report.GetProperty("success").GetBoolean();

            html.Append($"<div class=\"card {(success ? "ok" : "fail")}\">")
                .Append($"<b>{Encode(report.GetProperty("studentName").GetString())}</b> — ")
                .Append($"{Encode(report.GetProperty("fileName").GetString())} — ")
                .Append(success ? "собралось" : "не собралось")
                .Append("<ul>");

            foreach (var line in report.GetProperty("log").EnumerateArray())
                html.Append($"<li>{Encode(line.GetString())}</li>");

            html.Append("</ul></div>");
        }

        html.Append("</body></html>");
        return html.ToString();
    }

    private static string Encode(string? text) => WebUtility.HtmlEncode(text ?? "");
}
