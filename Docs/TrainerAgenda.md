# Trainer agenda

> **Status: removed (17/12/2026).** Class scheduling, bookings, the trainer agenda and reminders were removed from `thesis/core-use-cases` in commit `d4733db`. The full code lives in the `archive/scheduling-reminders-import` branch. This document describes that archived feature, not the current product.

In **Mi agenda**, a trainer can view assigned classes for the selected gym, browse seven-day windows, and open the existing assigned-student list. The agenda shows start and end times in Buenos Aires, room and cancellation status.

`GET /api/trainer/me/classes` uses the existing class agenda parameters (`from`, `to`, `page`, `pageSize`). Dates must include an explicit offset. The server derives the trainer and gym from the authenticated session, validates the selected membership revision, and counts and pages only assigned classes overlapping the requested window. Cancellations remain visible. The endpoint is read-only and requires no schema change.
