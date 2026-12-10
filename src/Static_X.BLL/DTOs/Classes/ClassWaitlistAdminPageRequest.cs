namespace BLL.DTOs.Classes;

public sealed class ClassWaitlistAdminPageRequest
{
    public ClassWaitlistAdminPageRequest(int page, int pageSize)
    {
        Page = page;
        PageSize = pageSize;
    }

    public int Page { get; }
    public int PageSize { get; }
}
