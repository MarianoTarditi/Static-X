namespace BLL.DTOs.Classes;

public sealed class ClassBookingListRequest
{
    public ClassBookingListRequest() { }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}
