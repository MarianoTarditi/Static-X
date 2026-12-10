namespace Entity;

public sealed class ClassWaitlistPositionProjection
{
    public ClassWaitlistPositionProjection(long position)
    {
        Position = position;
    }

    public long Position { get; }
}
