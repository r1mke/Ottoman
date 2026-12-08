import 'package:flutter/material.dart';
import 'package:ottoman_core/ottoman_core.dart';

import '../appointments/appointment_dialogs.dart';

/// Shown when the server refused a change of a barber's hours or status because future bookings would no longer
/// fit. Each booking is moved or cancelled through the existing flow (the client gets a notification either way);
/// returns true once all of them are handled, so the caller can save the change again.
Future<bool> resolveAffectedBookings(
  BuildContext context, {
  required CatalogApi catalog,
  required ReservationsApi reservations,
  required String message,
  required List<BookingClash> clashes,
  String? leavingEmployeeId,
}) async =>
    await showDialog<bool>(
      context: context,
      builder: (_) => _AffectedBookingsDialog(
        catalog: catalog,
        reservations: reservations,
        message: message,
        clashes: clashes,
        leavingEmployeeId: leavingEmployeeId,
      ),
    ) ??
    false;

class _AffectedBookingsDialog extends StatefulWidget {
  const _AffectedBookingsDialog({
    required this.catalog,
    required this.reservations,
    required this.message,
    required this.clashes,
    this.leavingEmployeeId,
  });

  final String? leavingEmployeeId;
  final CatalogApi catalog;
  final ReservationsApi reservations;
  final String message;
  final List<BookingClash> clashes;

  @override
  State<_AffectedBookingsDialog> createState() =>
      _AffectedBookingsDialogState();
}

class _AffectedBookingsDialogState extends State<_AffectedBookingsDialog> {
  late final List<BookingClash> _open = [...widget.clashes];
  String? _error;

  void _done(BookingClash c) => setState(() {
    _open.remove(c);
    _error = null;
  });

  Future<void> _move(BookingClash c) async {
    try {
      final r = await widget.reservations.get(c.reservationId);
      if (!mounted) return;
      final moved = await showDialog<bool>(
        context: context,
        builder: (_) => RescheduleDialog(
          catalog: widget.catalog,
          reservations: widget.reservations,
          reservation: r,
          leavingEmployeeId: widget.leavingEmployeeId,
        ),
      );
      if (moved == true) _done(c);
    } on AppException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Future<void> _cancel(BookingClash c) async {
    final t = AppLocalizations.of(context);
    final reason = await showCancelReasonDialog(
      context,
      summary: '${c.clientName} · ${c.localStart}',
      reasonRequired: true,
      title: t.cancelBooking,
    );
    if (reason == null) return;
    try {
      await widget.reservations.cancel(c.reservationId, reason: reason);
      _done(c);
    } on AppException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    final scheme = Theme.of(context).colorScheme;
    return AlertDialog(
      title: DialogHeader(t.affectedBookingsTitle),
      content: SizedBox(
        width: 520,
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(widget.message, key: const Key('affected_message')),
            const SizedBox(height: 8),
            Text(
              t.affectedBookingsHint,
              style: TextStyle(color: scheme.onSurfaceVariant, fontSize: 12),
            ),
            const SizedBox(height: 12),
            if (_open.isEmpty)
              Text(
                t.affectedBookingsResolved,
                key: const Key('affected_resolved'),
                style: const TextStyle(fontWeight: FontWeight.w700),
              ),
            for (final c in _open)
              ListTile(
                key: Key('affected_${c.reservationId}'),
                contentPadding: EdgeInsets.zero,
                leading: const Icon(Icons.event_busy_outlined),
                title: Text(c.clientName),
                subtitle: Text(c.localStart),
                trailing: Wrap(
                  spacing: 4,
                  children: [
                    TextButton(
                      key: Key('affected_move_${c.reservationId}'),
                      onPressed: () => _move(c),
                      child: Text(t.reschedule),
                    ),
                    TextButton(
                      key: Key('affected_cancel_${c.reservationId}'),
                      onPressed: () => _cancel(c),
                      child: Text(t.cancelBooking),
                    ),
                  ],
                ),
              ),
            if (_error != null)
              Padding(
                padding: const EdgeInsets.only(top: 8),
                child: Text(_error!, style: TextStyle(color: scheme.error)),
              ),
          ],
        ),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.pop(context, false),
          child: Text(t.close),
        ),
        FilledButton(
          key: const Key('affected_save_again'),
          onPressed: _open.isEmpty ? () => Navigator.pop(context, true) : null,
          child: Text(t.saveAgain),
        ),
      ],
    );
  }
}
