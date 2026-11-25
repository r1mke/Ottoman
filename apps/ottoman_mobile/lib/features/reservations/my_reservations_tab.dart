import 'package:flutter/material.dart';
import 'package:ottoman_core/ottoman_core.dart';

import 'reschedule_page.dart';

/// The client's own appointments, upcoming and past, with changing the time and cancellation.
class MyReservationsTab extends StatelessWidget {
  const MyReservationsTab({
    super.key,
    required this.catalog,
    required this.reservations,
    required this.reviews,
  });

  final CatalogApi catalog;
  final ReservationsApi reservations;
  final ReviewsApi reviews;

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    return DefaultTabController(
      length: 2,
      child: Column(
        children: [
          TabBar(
            tabs: [
              Tab(text: t.upcoming),
              Tab(text: t.past),
            ],
          ),
          Expanded(
            child: TabBarView(
              children: [
                _List(
                  catalog: catalog,
                  reservations: reservations,
                  reviews: reviews,
                  upcoming: true,
                ),
                _List(
                  catalog: catalog,
                  reservations: reservations,
                  reviews: reviews,
                  upcoming: false,
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _List extends StatefulWidget {
  const _List({
    required this.catalog,
    required this.reservations,
    required this.reviews,
    required this.upcoming,
  });

  final CatalogApi catalog;
  final ReservationsApi reservations;
  final ReviewsApi reviews;
  final bool upcoming;

  @override
  State<_List> createState() => _ListState();
}

class _ListState extends State<_List> {
  int _version = 0;

  Future<void> _cancel(Reservation r) async {
    final messenger = ScaffoldMessenger.of(context);
    final reason = await showCancelReasonDialog(
      context,
      summary: '${r.localDate} ${r.localTime}',
      reasonRequired: false,
    );
    if (reason == null) return;
    try {
      await widget.reservations.cancel(
        r.id,
        reason: reason.isEmpty ? null : reason,
      );
      if (mounted) setState(() => _version++);
    } on AppException catch (e) {
      // The server states why (e.g. inside the cancellation window).
      messenger.showSnackBar(SnackBar(content: Text(e.message)));
      if (mounted) setState(() => _version++);
    }
  }

  /// Opens the calendar of the same barber; the list reloads when a new time was saved.
  Future<void> _reschedule(Reservation r) async {
    final saved = await Navigator.of(context).push<Reservation>(
      MaterialPageRoute(
        builder: (_) => ReschedulePage(
          catalog: widget.catalog,
          reservations: widget.reservations,
          reservation: r,
        ),
      ),
    );
    if (saved != null && mounted) setState(() => _version++);
  }

  /// A finished appointment can be rated twice over: the barber, and each service it included.
  Future<void> _review(Reservation r) async {
    final t = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    final services = <int, String>{
      for (final i in r.items) i.serviceId: i.name,
    };
    final pick = await showModalBottomSheet<(String, String, String)>(
      context: context,
      builder: (ctx) => SafeArea(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(20, 20, 20, 8),
              child: Text(
                t.reviewWhat,
                style: Theme.of(ctx).textTheme.titleMedium
                    ?.copyWith(fontWeight: FontWeight.w700),
              ),
            ),
            ListTile(
              key: const Key('review_pick_employee'),
              leading: const Icon(Icons.person_outline),
              title: Text(r.employeeName),
              subtitle: Text(t.reviewTargetEmployee),
              onTap: () => Navigator.pop(ctx, (
                ReviewTarget.employee,
                r.employeeId,
                r.employeeName,
              )),
            ),
            for (final s in services.entries)
              ListTile(
                key: Key('review_pick_service_${s.key}'),
                leading: const Icon(Icons.content_cut),
                title: Text(s.value),
                subtitle: Text(t.reviewTargetService),
                onTap: () => Navigator.pop(ctx, (
                  ReviewTarget.service,
                  '${s.key}',
                  s.value,
                )),
              ),
            const SizedBox(height: 8),
          ],
        ),
      ),
    );
    if (pick == null || !mounted) return;
    final saved = await showReviewDialog(
      context,
      api: widget.reviews,
      targetType: pick.$1,
      targetKey: pick.$2,
      title: pick.$3,
    );
    if (saved) messenger.showSnackBar(SnackBar(content: Text(t.reviewSaved)));
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    return AsyncView<Paged<Reservation>>(
      key: ValueKey(_version),
      load: () => widget.reservations.list(upcoming: widget.upcoming),
      skeleton: const ListSkeleton(rowHeight: 110),
      isEmpty: (p) => p.items.isEmpty,
      emptyMessage: t.noAppointments,
      builder: (context, page, reload) => RefreshIndicator(
        onRefresh: reload,
        child: ListView.separated(
          padding: const EdgeInsets.all(16),
          itemCount: page.items.length,
          separatorBuilder: (_, _) => const SizedBox(height: 12),
          itemBuilder: (context, i) => ReservationCard(
            reservation: page.items[i],
            onCancel: page.items[i].canCancel
                ? () => _cancel(page.items[i])
                : null,
            onReschedule: page.items[i].canReschedule
                ? () => _reschedule(page.items[i])
                : null,
            onReview: page.items[i].status == ReservationStatus.completed
                ? () => _review(page.items[i])
                : null,
          ),
        ),
      ),
    );
  }
}

class ReservationCard extends StatelessWidget {
  const ReservationCard({
    super.key,
    required this.reservation,
    this.onCancel,
    this.onReview,
    this.onReschedule,
  });

  final Reservation reservation;
  final VoidCallback? onCancel;

  /// Offered while the server allows the client to move it.
  final VoidCallback? onReschedule;

  /// Offered for finished appointments: rate the barber.
  final VoidCallback? onReview;

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    final scheme = Theme.of(context).colorScheme;
    final r = reservation;
    final inactive =
        r.status == ReservationStatus.cancelled ||
        r.status == ReservationStatus.noShow;

    return Card(
      key: Key('reservation_${r.id}'),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Expanded(
                  child: Text(
                    '${r.localDate} · ${r.localTime}',
                    style: const TextStyle(
                      fontWeight: FontWeight.w800,
                      fontSize: 16,
                    ),
                  ),
                ),
                Chip(
                  label: Text(reservationLabel(t, r)),
                  backgroundColor: inactive
                      ? scheme.errorContainer
                      : scheme.secondaryContainer,
                  visualDensity: VisualDensity.compact,
                ),
              ],
            ),
            if (r.isPending)
              Padding(
                padding: const EdgeInsets.only(bottom: 4),
                child: Text(
                  t.pendingBookingHint,
                  key: Key('pending_hint_${r.id}'),
                  style: TextStyle(color: scheme.tertiary, fontSize: 12),
                ),
              ),
            if (r.declined && r.cancelReason != null)
              Padding(
                padding: const EdgeInsets.only(bottom: 4),
                child: Text(
                  r.cancelReason!,
                  key: Key('declined_reason_${r.id}'),
                  style: TextStyle(color: scheme.error, fontSize: 12),
                ),
              ),
            const SizedBox(height: 4),
            Text(r.serviceNames),
            Text(
              r.employeeName,
              style: TextStyle(color: scheme.onSurfaceVariant),
            ),
            const SizedBox(height: 4),
            Text(
              '${t.minutesShort(r.totalDurationMinutes)} · ${r.totalPrice.toStringAsFixed(2)} ${t.currencyShort}',
              style: const TextStyle(fontWeight: FontWeight.w700),
            ),
            if (onReview != null)
              Align(
                alignment: Alignment.centerRight,
                child: TextButton.icon(
                  key: Key('review_${r.id}'),
                  onPressed: onReview,
                  icon: const Icon(Icons.star_outline),
                  label: Text(t.writeReview),
                ),
              ),
            if (onCancel != null || onReschedule != null)
              Align(
                alignment: Alignment.centerRight,
                child: Wrap(
                  spacing: 4,
                  children: [
                    if (onReschedule != null)
                      TextButton.icon(
                        key: Key('reschedule_${r.id}'),
                        onPressed: onReschedule,
                        icon: const Icon(Icons.edit_calendar_outlined),
                        label: Text(t.rescheduleBooking),
                      ),
                    if (onCancel != null)
                      TextButton(
                        key: Key('cancel_${r.id}'),
                        onPressed: onCancel,
                        child: Text(t.cancelBooking),
                      ),
                  ],
                ),
              ),
          ],
        ),
      ),
    );
  }
}
