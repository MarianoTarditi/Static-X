namespace BLL.DTOs.Gyms;

/// <summary>Carries the stored binary logo and its validated media type.</summary>
public sealed class GymLogoResponse
{
    public GymLogoResponse(byte[] content, string mediaType)
    {
        Content = content;
        MediaType = mediaType;
    }

    public byte[] Content { get; }
    public string MediaType { get; }
}
