namespace BLL;

/// <summary>Calcula aniversarios mensuales UTC sin perder el día original por ajustes de fin de mes.</summary>
public static class GymSubscriptionCalendar
{
    /// <summary>Obtiene el aniversario desde el ancla original y conserva la hora y precisión UTC.</summary>
    public static DateTimeOffset Anniversary(DateTimeOffset anchor, int sequence)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sequence);
        return anchor.ToUniversalTime().AddMonths(sequence);
    }

    /// <summary>Desplaza el aniversario por la duración acumulada de pausas sin modificar su ancla.</summary>
    public static DateTimeOffset EffectiveBoundary(DateTimeOffset anchor, int sequence, TimeSpan pausedDuration)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pausedDuration.Ticks);
        return Anniversary(anchor, sequence).Add(pausedDuration);
    }
}
