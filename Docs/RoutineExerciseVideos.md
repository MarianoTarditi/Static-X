# Demonstration videos in routines

In the routine builder, the trainer can add an exercise from the gym's video library or link a demonstration to an existing exercise. The link is optional and can be removed. A student with current coverage can open **Ver demostración** from the exercise in their published routine.

Routine publication accepts an optional `videoId` on each exercise. It must identify an exercise video in the selected gym. The server rechecks that condition inside the publication transaction; an unavailable video returns `400` without updating the routine. Published exercises return `videoId` when linked. Playback uses the existing protected video content endpoint and does not expose the storage URL.

Deleting a video clears the links to it while preserving the exercises. Migration `20261211203939_AddRoutineExerciseVideo` is prepared and unapplied.
