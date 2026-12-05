namespace BLL.DTOs.Gyms;

/// <summary>Carries raw logo bytes without client-supplied image metadata.</summary>
public sealed class GymLogoUpload
{
    public const int MaxBytes = 1024 * 1024;

    public GymLogoUpload(byte[] content)
    {
        Content = content;
    }

    public byte[] Content { get; }
}
