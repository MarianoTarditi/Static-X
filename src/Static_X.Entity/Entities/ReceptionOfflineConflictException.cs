namespace Entity;

public sealed class ReceptionOfflineConflictException : InvalidOperationException
{
    public ReceptionOfflineConflictException(string message) : base(message) { }
}
