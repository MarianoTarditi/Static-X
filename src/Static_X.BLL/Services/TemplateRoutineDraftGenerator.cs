using BLL.DTOs.Students;
using BLL.Services.Interfaces;

namespace BLL;

/// <summary>Produces an offline deterministic draft for trainer review without invoking an external service.</summary>
public sealed class TemplateRoutineDraftGenerator : IRoutineDraftGenerator
{
    /// <summary>Creates a bounded multi-day training template from the normalized goal and schedule.</summary>
    public Task<RoutineDraftGeneration> GenerateAsync(RoutineAiBriefRequest brief, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var walking = brief.Goal == "endurance" || brief.Restrictions.Contains("limited-knee-flexion");
        var exercise = walking ? "Caminata suave" : "Sentadillas sin carga";
        var days = Enumerable.Range(1, brief.DaysPerWeek).Select(day => new RoutineDayRequest
        {
            Name = $"Día {day}",
            Exercises = [new RoutineExerciseRequest { Name = exercise, Sets = 3, Repetitions = walking ? null : 10,
                DurationSeconds = walking ? 60 : null, RestSeconds = 60 }]
        }).ToArray();
        return Task.FromResult(new RoutineDraftGeneration(new PublishRoutineRequest
        {
            Title = "Rutina inicial para revisión",
            Instructions = "Adaptá los ejercicios al alumno antes de publicar.",
            Days = days
        }, "template"));
    }
}
