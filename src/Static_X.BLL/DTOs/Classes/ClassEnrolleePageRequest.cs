namespace BLL.DTOs.Classes;

public sealed class ClassEnrolleePageRequest
{
    public ClassEnrolleePageRequest(int page, int pageSize)
    {
        Page = page;
        PageSize = pageSize;
    }

    public int Page { get; }
    public int PageSize { get; }
}
