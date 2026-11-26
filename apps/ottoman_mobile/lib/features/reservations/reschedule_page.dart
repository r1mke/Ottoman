import 'package:flutter/material.dart';
import 'package:ottoman_core/ottoman_core.dart';

/// The client moves their own appointment to another free time of the same barber, for the same services.
/// The calendar shows the booking's own time as free (it is being given up). The server checks ownership, the
/// deadline and that the new time is still free; its answer (the saved time or the reason) is shown here.
class ReschedulePage extends StatefulWidget {
  const ReschedulePage({
    super.key,
    required this.catalog,
    required this.reservations,
    required this.reservation,
  });

  final CatalogApi catalog;
  final ReservationsApi reservations;
  final Reservation reservation;

  @override
  State<ReschedulePage> createState() => _ReschedulePageState();
}

class _ReschedulePageState extends State<ReschedulePage> {
  final _controller = SlotSelectorController();
  DateTime? _start;
  Availability? _availability;
  bool _busy = false;
  String? _error;

  Reservation get r => widget.reservation;

  String? get _chosenLabel {
    final a = _availability;
    final s = _start;
    if (a == null || s == null) return null;
    return '${a.date} ${a.localTimes[a.starts.indexOf(s)]}';
  }

  Future<void> _confirmAndSave() async {
    final t = AppLocalizations.of(context);
    final when = _chosenLabel;
    if (when == null) return;
    final ok = await confirmAction(
      context,
      title: t.rescheduleBooking,
      message: t.rescheduleQuestion('${r.localDate} ${r.localTime}', when),
      confirmLabel: t.rescheduleBooking,
    );
    if (ok && mounted) await _save();
  }

  Future<void> _save() async {
    final start = _start;
    if (start == null) return;
    final t = AppLocalizations.of(context);
    final navigator = Navigator.of(context);
    final messenger = ScaffoldMessenger.of(context);
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final saved = await widget.reservations.reschedule(r.id, startUtc: start);
      messenger.showSnackBar(
        SnackBar(
          key: const Key('rescheduled_snack'),
          content: Text(
            saved.isPending
                ? t.rescheduledPending('${saved.localDate} ${saved.localTime}')
                : t.rescheduledTo('${saved.localDate} ${saved.localTime}'),
          ),
        ),
      );
      navigator.pop(saved);
    } on AppException catch (e) {
      if (!mounted) return;
      if (e.isConflict) await _controller.reload();
      if (!mounted) return;
      // The server says why (taken meanwhile, too late to change, ...).
      setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    final scheme = Theme.of(context).colorScheme;
    return PopScope(
      canPop: !_busy,
      child: Scaffold(
        appBar: AppBar(title: Text(t.rescheduleBooking)),
        body: Column(
          children: [
            Expanded(
              child: ListView(
                padding: const EdgeInsets.all(16),
                children: [
                  Text(
                    r.serviceNames,
                    style: const TextStyle(
                      fontWeight: FontWeight.w800,
                      fontSize: 16,
                    ),
                  ),
                  Text(
                    r.employeeName,
                    style: TextStyle(color: scheme.onSurfaceVariant),
                  ),
                  const SizedBox(height: 4),
                  Text(
                    t.currentBookingTime('${r.localDate} ${r.localTime}'),
                    key: const Key('current_time'),
                  ),
                  const SizedBox(height: 8),
                  SlotSelector(
                    catalog: widget.catalog,
                    employeeId: r.employeeId,
                    serviceIds: r.items.map((i) => i.serviceId).toList(),
                    excludeReservationId: r.id,
                    controller: _controller,
                    rich: true,
                    onChanged: (start, availability) => setState(() {
                      _start = start;
                      _availability = availability;
                      _error = null;
                    }),
                  ),
                ],
              ),
            ),
            SafeArea(
              child: Padding(
                padding: const EdgeInsets.all(16),
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    // Fixed bottom area: see the booking page, the message must not end up below the visible part of the list.
                    if (_error != null)
                      Padding(
                        padding: const EdgeInsets.only(bottom: 8),
                        child: Text(
                          _error!,
                          key: const Key('reschedule_error'),
                          textAlign: TextAlign.center,
                          style: TextStyle(color: scheme.error),
                        ),
                      ),
                    if (_chosenLabel != null)
                      Padding(
                        padding: const EdgeInsets.only(bottom: 8),
                        child: Text(
                          _chosenLabel!,
                          key: const Key('new_time'),
                          textAlign: TextAlign.center,
                          style: const TextStyle(fontWeight: FontWeight.w700),
                        ),
                      ),
                    FilledButton(
                      key: const Key('reschedule_save'),
                      onPressed: (_start == null || _busy)
                          ? null
                          : _confirmAndSave,
                      child: _busy
                          ? const SizedBox(
                              width: 20,
                              height: 20,
                              child: CircularProgressIndicator(strokeWidth: 2),
                            )
                          : Text(t.rescheduleBooking),
                    ),
                  ],
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}
