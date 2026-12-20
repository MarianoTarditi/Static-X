using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL;

internal static class StudentRoutineConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<StudentExerciseCompletion>(completion =>
        {
            completion.ToTable("StudentExerciseCompletions");
            completion.HasKey(c => new { c.StudentId, c.RoutineRevision, c.BusinessDate, c.DayPosition, c.ExercisePosition });
            // The student owns the history; publishing a revision replaces exercise rows.
            completion.HasOne<Student>().WithMany().HasForeignKey(c => c.StudentId).OnDelete(DeleteBehavior.Restrict);
            // Marks belong to one routine; deleting that routine removes its progress history.
            completion.HasOne<StudentRoutine>().WithMany().HasForeignKey(c => c.RoutineId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<StudentRoutine>(routine =>
        {
            routine.HasKey(r => r.Id);
            routine.Property(r => r.Revision).IsConcurrencyToken();
            routine.Property(r => r.Name).HasMaxLength(200).IsRequired();
            routine.Property(r => r.Instructions).HasMaxLength(2000);
            // Backstop for the case-insensitive per-student name rule enforced under the tenant lock.
            routine.HasIndex(r => new { r.StudentId, r.Name }).IsUnique();
            routine.HasOne<Student>().WithMany().HasForeignKey(r => r.StudentId).OnDelete(DeleteBehavior.Restrict);
            routine.HasMany(r => r.Days).WithOne().HasForeignKey(d => d.RoutineId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<StudentRoutineDay>(day =>
        {
            day.HasKey(d => new { d.RoutineId, d.Position });
            day.Property(d => d.Name).HasMaxLength(200);
            day.Property(d => d.Instructions).HasMaxLength(2000);
            day.ToTable("StudentRoutineDays", table => table.HasCheckConstraint("CK_StudentRoutineDays_Position", "[Position] >= 0"));
            day.HasMany(d => d.Exercises).WithOne().HasForeignKey(e => new { e.RoutineId, e.DayPosition })
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<StudentRoutineExercise>(exercise =>
        {
            exercise.HasKey(e => new { e.RoutineId, e.DayPosition, e.Position });
            exercise.Property(e => e.Name).HasMaxLength(200).IsRequired();
            exercise.Property(e => e.Notes).HasMaxLength(2000);
            exercise.ToTable("StudentRoutineExercises", table => table.HasCheckConstraint("CK_StudentRoutineExercises_Values",
                "[Position] >= 0 AND [Sets] > 0 AND (([Repetitions] IS NOT NULL AND [Repetitions] > 0 AND [DurationSeconds] IS NULL) OR ([DurationSeconds] IS NOT NULL AND [DurationSeconds] > 0 AND [Repetitions] IS NULL)) AND ([RestSeconds] IS NULL OR [RestSeconds] >= 0)"));
        });
    }
}
