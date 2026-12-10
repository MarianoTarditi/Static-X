using BLL.DTOs.Reception;

namespace BLL.Services.Interfaces;

public interface IReceptionPassProtector
{
    string Protect(ReceptionPassPayload payload);
    ReceptionPassPayload? Unprotect(string? pass);
}
