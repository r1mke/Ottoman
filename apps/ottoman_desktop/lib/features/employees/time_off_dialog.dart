import 'package:flutter/material.dart';
import 'package:ottoman_core/ottoman_core.dart';

import 'affected_bookings_dialog.dart';

/// A barber's time off: the planned list, adding a period and removing one. The server refuses a period that overlaps
/// bookings and lists them; the admin then moves or cancels them, or adds the time off anyway (the bookings stay and
/// each client is notified). The times typed here are the computer's local time, sent to the server as UTC.
class TimeOffDialog extends StatefulWidget {
  const TimeOffDialog({
    super.key,
    required this.catalog,
    required this.employee,
    this.reservations,
  });

  final CatalogApi catalog;
  final Employee employee;
  final ReservationsApi? reservations;

  @override
  State<TimeOffDialog> createState() => _TimeOffDialogState();
}

class _TimeOffDialogState extends State<TimeOffDialog> {
  final _fromDate = TextEditingController();
  final _fromTime = TextEditingController(text: '09:00');
  final _toDate = TextEditingController();
  final _toTime = TextEditingController(text: '17:00');
  final _reason = TextEditingController();

  List<TimeOff>? _items;
  Object? _loadError;
  bool _busy = false;
  String? _error;
  String? _info;
  List<BookingClash> _clashes = const [];

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    for (final c in [_fromDate, _fromTime, _toDate, _toTime, _reason]) {
      c.dispose();
    }
    super.dispose();
  }

  Future<void> _load() async {
    try {
      final items = await widget.catalog.timeOff(widget.employee.id);
      if (mounted) setState(() => _items = items);
    } catch (e) {
      if (mounted) setState(() => _loadError = e);
    }
  }

  static final _dateRe = RegExp(r'^(\d{1,2})\.(\d{1,2})\.(\d{4})\.?$');
  static final _timeRe = RegExp(r'^(\d{1,2}):(\d{2})$');

  /// "dd.MM.yyyy." + "HH:mm" as a local time, or null when either does not read.
  static DateTime? _parse(String date, String time) {
    final d = _dateRe.firstMatch(date.trim());
    final t = _timeRe.firstMatch(time.trim());
    if (d == null || t == null) return null;
    final (day, month, year) = (
      int.parse(d[1]!),
      int.parse(d[2]!),
      int.parse(d[3]!),
    );
    final (hour, minute) = (int.parse(t[1]!), int.parse(t[2]!));
    if (month < 1 || month > 12 || day < 1 || hour > 23 || minute > 59) {
      return null;
    }
    final value = DateTime(year, month, day, hour, minute);
    return value.day == day && value.month == month
        ? value
        : null; // 31.02. rolls over: not a date
  }

  static String _day(DateTime d) {
    String two(int n) => n.toString().padLeft(2, '0');
    return '${two(d.day)}.${two(d.month)}.${d.year}.';
  }

  DateTime? _fromDay;
  DateTime? _toDay;

  /// Dates are picked, never typed. The end cannot be before the start, so it follows a later start.
  Future<void> _pickDay({required bool isStart}) async {
    final now = DateTime.now();
    final today = DateTime(now.year, now.month, now.day);
    final first = isStart ? today : _fromDay ?? today;
    final current = isStart ? _fromDay : _toDay;
    final day = await showDatePicker(
      context: context,
      initialDate: current ?? first,
      firstDate: first,
      lastDate: DateTime(now.year + 2, 12, 31),
    );
    if (day == null || !mounted) return;
    setState(() {
      if (isStart) {
        _fromDay = day;
        _fromDate.text = _day(day);
        if (_toDay == null || _toDay!.isBefore(day)) {
          _toDay = day;
          _toDate.text = _day(day);
        }
      } else {
        _toDay = day;
        _toDate.text = _day(day);
      }
    });
  }

  Widget _dateField(
    String key,
    TextEditingController c,
    String label, {
    required bool isStart,
  }) => SizedBox(
    width: 160,
    child: TextField(
      key: Key(key),
      controller: c,
      enabled: !_busy,
      readOnly: true,
      onTap: () => _pickDay(isStart: isStart),
      decoration: InputDecoration(
        labelText: label,
        isDense: true,
        suffixIcon: const Icon(Icons.event_outlined, size: 18),
      ),
    ),
  );

  static String _show(DateTime utc) {
    final l = utc.toLocal();
    String two(int n) => n.toString().padLeft(2, '0');
    return '${two(l.day)}.${two(l.month)}.${l.year}. ${two(l.hour)}:${two(l.minute)}';
  }

  Future<void> _add({bool force = false}) async {
    final t = AppLocalizations.of(context);
    final start = _parse(_fromDate.text, _fromTime.text);
    final end = _parse(_toDate.text, _toTime.text);
    if (start == null || end == null) {
      setState(() {
        _error = t.timeOffInvalid;
        _clashes = const [];
      });
      return; // nothing is sent
    }
    if (!end.isAfter(start)) {
      setState(() {
        _error = t.timeOffEndBeforeStart;
        _clashes = const [];
      });
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
      _info = null;
    });
    try {
      await widget.catalog.addTimeOff(
        widget.employee.id,
        startUtc: start,
        endUtc: end,
        reason: _reason.text.trim().isEmpty ? null : _reason.text.trim(),
        force: force,
      );
      _reason.clear();
      _clashes = const [];
      _info = t.timeOffAdded;
      await _load();
    } on AppException catch (e) {
      setState(() {
        _error = e.detail;
        _clashes = BookingClash.fromError(e);
      });
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _forceAdd() async {
    final t = AppLocalizations.of(context);
    final ok = await confirmAction(
      context,
      title: t.timeOffForceTitle,
      message: t.timeOffForceQuestion,
      confirmLabel: t.timeOffForceConfirm,
    );
    if (ok && mounted) await _add(force: true);
  }

  Future<void> _resolve() async {
    final reservations = widget.reservations;
    if (reservations == null || _clashes.isEmpty) return;
    final handled = await resolveAffectedBookings(
      context,
      catalog: widget.catalog,
      reservations: reservations,
      message: _error ?? '',
      clashes: _clashes,
    );
    if (handled && mounted) await _add(); // every booking was moved or cancelled: the plain request now passes
  }

  Future<void> _remove(TimeOff item) async {
    final t = AppLocalizations.of(context);
    final ok = await confirmAction(
      context,
      title: t.delete,
      message: t.timeOffRemoveQuestion(
        '${_show(item.startUtc)} – ${_show(item.endUtc)}',
      ),
      confirmLabel: t.delete,
    );
    if (!ok || !mounted) return;
    try {
      await widget.catalog.removeTimeOff(widget.employee.id, item.id);
      if (mounted) setState(() => _info = t.timeOffRemoved);
      await _load();
    } on AppException catch (e) {
      if (mounted) setState(() => _error = e.detail);
    }
  }

  Widget _field(
    String key,
    TextEditingController c,
    String label, {
    double width = 130,
    String? hint,
  }) => SizedBox(
    width: width,
    child: TextField(
      key: Key(key),
      controller: c,
      enabled: !_busy,
      decoration: InputDecoration(
        labelText: label,
        hintText: hint,
        isDense: true,
      ),
    ),
  );

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    return AlertDialog(
      title: DialogHeader(t.timeOffTitle(widget.employee.fullName)),
      content: SizedBox(
        width: 640,
        height: 460,
        child: _loadError != null
            ? ErrorView(
                message: _loadError is AppException
                    ? (_loadError as AppException).message
                    : t.genericError,
              )
            : _items == null
            ? const Center(child: CircularProgressIndicator())
            : ListView(
                children: [
                  if (_items!.isEmpty)
                    Padding(
                      padding: const EdgeInsets.symmetric(vertical: 8),
                      child: Text(
                        t.timeOffNone,
                        key: const Key('timeoff_none'),
                      ),
                    ),
                  for (final item in _items!)
                    ListTile(
                      key: Key('timeoff_${item.id}'),
                      dense: true,
                      title: Text(
                        '${_show(item.startUtc)} – ${_show(item.endUtc)}',
                      ),
                      subtitle: item.reason == null ? null : Text(item.reason!),
                      trailing: IconButton(
                        key: Key('timeoff_delete_${item.id}'),
                        tooltip: t.delete,
                        icon: const Icon(Icons.delete_outline),
                        onPressed: _busy ? null : () => _remove(item),
                      ),
                    ),
                  const Divider(height: 24),
                  Wrap(
                    spacing: 8,
                    runSpacing: 8,
                    children: [
                      _dateField(
                        'timeoff_from_date',
                        _fromDate,
                        t.timeOffFromDate,
                        isStart: true,
                      ),
                      _field(
                        'timeoff_from_time',
                        _fromTime,
                        t.timeOffFromTime,
                        width: 110,
                        hint: 'HH:mm',
                      ),
                      _dateField(
                        'timeoff_to_date',
                        _toDate,
                        t.timeOffToDate,
                        isStart: false,
                      ),
                      _field(
                        'timeoff_to_time',
                        _toTime,
                        t.timeOffToTime,
                        width: 110,
                        hint: 'HH:mm',
                      ),
                    ],
                  ),
                  const SizedBox(height: 8),
                  TextField(
                    key: const Key('timeoff_reason'),
                    controller: _reason,
                    enabled: !_busy,
                    maxLength: FieldLimits.timeOffReason,
                    decoration: InputDecoration(
                      labelText: t.cancelReasonOptionalLabel,
                      isDense: true,
                    ),
                  ),
                  if (_error != null)
                    Text(
                      _error!,
                      key: const Key('timeoff_error'),
                      style: TextStyle(
                        color: Theme.of(context).colorScheme.error,
                      ),
                    ),
                  if (_info != null)
                    Text(_info!, key: const Key('timeoff_info')),
                  if (_clashes.isNotEmpty)
                    Padding(
                      padding: const EdgeInsets.only(top: 8),
                      child: Wrap(
                        spacing: 8,
                        children: [
                          if (widget.reservations != null)
                            OutlinedButton(
                              key: const Key('timeoff_resolve'),
                              onPressed: _busy ? null : _resolve,
                              child: Text(t.affectedBookingsTitle),
                            ),
                          FilledButton.tonal(
                            key: const Key('timeoff_force'),
                            onPressed: _busy ? null : _forceAdd,
                            child: Text(t.timeOffForceConfirm),
                          ),
                        ],
                      ),
                    ),
                ],
              ),
      ),
      actions: [
        TextButton(
          onPressed: _busy ? null : () => Navigator.pop(context),
          child: Text(t.close),
        ),
        FilledButton(
          key: const Key('timeoff_add'),
          style: FilledButton.styleFrom(minimumSize: const Size(140, 44)),
          onPressed: (_busy || _items == null) ? null : _add,
          child: Text(t.timeOffAdd),
        ),
      ],
    );
  }
}
