namespace RLRentalApp.Core.Models.Enums;

public enum MonthlyStep { Payments, Services, OwnerExpenses, Rent, Fees, Statement, Email }
public enum MonthlyDecision { Pending, Reviewed, NotApplicable }
public enum MonthlyStatus { Pending, NeedsReview, Reviewed, NotApplicable, Posted, Changed }
