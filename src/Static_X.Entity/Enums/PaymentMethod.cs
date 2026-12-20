namespace Entity;

/// <summary>Payment methods. Card is retired for new payments and kept only so historical ledger rows stay readable; never renumber.</summary>
public enum PaymentMethod { Cash = 1, Transfer = 2, Card = 3 }
