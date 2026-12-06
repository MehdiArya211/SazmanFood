using DTO.User;

namespace Food.Tickets;

public static class TicketPrintPrivilege
{
    // This exception is evaluated against the authenticated session user, never client input.
    public static bool IsUnrestricted(UserSessionDTO? user) =>
        user != null && string.Equals(user.Username, "95003599", StringComparison.Ordinal);
}
