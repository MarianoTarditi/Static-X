namespace Entity;

/// <summary>Whitelisted sort keys for the gym payment transaction list; PaidOn is the backward-compatible default.</summary>
public enum PaymentTransactionSort { PaidOn = 0, RegisteredAt = 1, Receipt = 2, Student = 3, Method = 4, Amount = 5 }
