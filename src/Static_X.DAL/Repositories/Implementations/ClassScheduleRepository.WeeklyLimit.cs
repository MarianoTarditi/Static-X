using Entity;

namespace DAL.Repositories.Implementation;

/// <summary>Queries confirmed class bookings against the student's assigned plan.</summary>
public sealed partial class ClassScheduleRepository
{
    /// <summary>Finds students whose unreleased bookings exhaust the limit for the given class week.</summary>
    private IQueryable<int> StudentsAtWeeklyLimit(int gymId, DateTimeOffset classStart)
    {
        var (start, end) = ClassBookingWeek.For(classStart);
        var booked = from booking in context.ClassBookings
                     join session in context.GymClassSessions on new { booking.GymId, booking.ClassId }
                        equals new { session.GymId, ClassId = session.Id }
                     where booking.GymId == gymId && booking.ReleasedAt == null && !session.IsCancelled &&
                        session.StartsAt >= start && session.StartsAt < end
                     select booking;

        return from assignment in context.Set<StudentGymPlan>()
               join plan in context.Set<GymPlan>() on new { assignment.GymId, Id = assignment.PlanId } equals new { plan.GymId, plan.Id }
               where assignment.GymId == gymId && plan.WeeklyBookingLimit != null &&
                   booked.Count(booking => booking.StudentId == assignment.StudentId) >= plan.WeeklyBookingLimit
               select assignment.StudentId;
    }
}
