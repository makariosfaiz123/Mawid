namespace Mawid.Domain;

public enum AppointmentStatus : byte
{
    Confirmed = 0,
    CancelledByCustomer = 1,
    CancelledByOwner = 2,
    Completed = 3,
    NoShow = 4,
}

public enum AppointmentSource : byte
{
    Online = 0,
    Manual = 1,
}

public enum EmailKind : byte
{
    BookingConfirmation = 0,
    CancellationByCustomer = 1,
    CancellationByOwner = 2,
    Reminder = 3,
    PasswordReset = 4,
}
