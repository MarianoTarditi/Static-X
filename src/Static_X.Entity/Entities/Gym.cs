namespace Entity;

public class Gym
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;
    public int ReceptionGraceDays { get; set; }
    public int ReceptionWarningDays { get; set; }
    public long ReceptionDayPassPriceCents { get; set; }
    public long StudentEnrollmentFeeCents { get; set; }
    public int StudentCashDiscountBasisPoints { get; set; }
    public string? DisplayName { get; set; }
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? ContactEmail { get; set; }
}
