namespace Entity;

public sealed class DayPassSaleConflictException : InvalidOperationException
{
    public DayPassSaleConflictException(string message) : base(message) { }
}
