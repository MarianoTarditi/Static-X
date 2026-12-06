namespace BLL.DTOs.Classes;

public sealed class ClassAgendaRequest
{
    public ClassAgendaRequest() { }

    public string? From { get; set; }
    public string? To { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}
