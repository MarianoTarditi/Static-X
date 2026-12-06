namespace BLL.DTOs.Classes;

public sealed class ClassWaitlistPositionResponse
{
    public ClassWaitlistPositionResponse(long position)
    {
        Position = position;
    }

    public long Position { get; }
}
