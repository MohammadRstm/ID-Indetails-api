namespace ID_Indetails.api.DTO.Request.Company;

/// <summary>What the year starts with, in USD (below zero when the company starts it owing), and why.</summary>
public sealed record SetCashOpeningRequest(decimal Amount, string Reason);

/// <summary>Money put in (above zero) or taken out (below zero), in USD, on a day, and why.</summary>
public sealed record AddCashAdjustmentRequest(DateOnly Day, decimal Amount, string Reason);
