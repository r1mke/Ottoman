import 'package:flutter/material.dart';
import 'package:ottoman_core/ottoman_core.dart';

import 'slot_picker_page.dart';

/// Step 2 of booking: one or more services of the barber chosen in step 1, with the total price and time.
/// Step 3 is the time. Only that barber's services are listed (the server filters them and checks them again when
/// the booking is sent).
class ServicePickerTab extends StatefulWidget {
  const ServicePickerTab({
    super.key,
    required this.catalog,
    required this.reservations,
    required this.reviews,
    required this.recommendations,
    required this.employee,
    required this.onBooked,
  });

  /// The barber chosen in step 1.
  final Employee employee;

  final CatalogApi catalog;
  final ReservationsApi reservations;
  final ReviewsApi reviews;
  final RecommendationsApi recommendations;

  /// Called after a successful booking so other tabs can refresh.
  final VoidCallback onBooked;

  @override
  State<ServicePickerTab> createState() => _ServicePickerTabState();
}

class _ServicePickerTabState extends State<ServicePickerTab> {
  final _selected = <int>{};

  // Ratings are decoration: a failure must not break the list, so errors become "nothing to show".
  late final Future<Map<String, ReviewSummary>> _ratings = widget.reviews
      .summary(ReviewTarget.service)
      .catchError((_) => <String, ReviewSummary>{});

  /// Personal suggestions among this barber's services (the server ranks them and says why).
  late final Future<List<Recommended<Service>>> _recommended = widget
      .recommendations
      .services(employeeId: widget.employee.id, count: 3)
      .catchError((_) => <Recommended<Service>>[]);

  void _continue(List<Service> chosen) {
    Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => SlotPickerPage(
          catalog: widget.catalog,
          reservations: widget.reservations,
          employee: widget.employee,
          services: chosen,
          onBooked: widget.onBooked,
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    return AsyncView<List<Service>>(
      load: () => widget.catalog.services(employeeId: widget.employee.id),
      skeleton: const ListSkeleton(),
      isEmpty: (s) => s.isEmpty,
      emptyMessage: t.barberHasNoServices,
      builder: (context, services, reload) {
        final picking = ServicePicking(services);
        final chosen = services.where((s) => _selected.contains(s.id)).toList();
        final total = chosen.fold<double>(0, (a, s) => a + s.price);
        final minutes = chosen.fold<int>(0, (a, s) => a + s.durationMinutes);

        return Column(
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 16, 16, 0),
              child: Align(
                alignment: Alignment.centerLeft,
                child: Text(
                  t.chooseServicesOf(widget.employee.fullName),
                  key: const Key('services_of_hint'),
                  style: TextStyle(
                    color: Theme.of(context).colorScheme.onSurfaceVariant,
                  ),
                ),
              ),
            ),
            FutureBuilder<List<Recommended<Service>>>(
              future: _recommended,
              builder: (context, snap) {
                // Only what this barber offers right now (the list below), even if the server knew more.
                final offered = services.map((s) => s.id).toSet();
                final picks = (snap.data ?? const <Recommended<Service>>[])
                    .where((p) => offered.contains(p.item.id))
                    .toList();
                if (picks.isEmpty) return const SizedBox.shrink();
                return _RecommendedServices(
                  picks: picks,
                  selected: _selected,
                  onPick: (s) => setState(() => picking.add(_selected, s.id)),
                );
              },
            ),
            Expanded(
              child: RefreshIndicator(
                onRefresh: reload,
                child: ListView.separated(
                  padding: const EdgeInsets.all(16),
                  itemCount: services.length,
                  separatorBuilder: (_, _) => const SizedBox(height: 12),
                  itemBuilder: (context, i) {
                    final s = services[i];
                    final inside = picking.containedIn(s.id, _selected);
                    return Card(
                      child: CheckboxListTile(
                        key: Key('service_${s.id}'),
                        secondary: ClipRRect(
                          borderRadius: BorderRadius.circular(10),
                          child: NetworkPicture(
                            url: s.imageUrl,
                            width: 48,
                            height: 48,
                            fallbackIcon: Icons.content_cut,
                          ),
                        ),
                        value: _selected.contains(s.id) || inside != null,
                        // Already part of a chosen combination: shown ticked and locked, with the reason below.
                        onChanged: inside != null
                            ? null
                            : (v) => setState(
                                () => v!
                                    ? picking.add(_selected, s.id)
                                    : _selected.remove(s.id),
                              ),
                        title: Text(
                          s.name,
                          style: const TextStyle(fontWeight: FontWeight.w700),
                        ),
                        subtitle: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(
                              [
                                if (s.description != null) s.description!,
                                '${t.minutesShort(s.durationMinutes)} · ${s.price.toStringAsFixed(2)} ${t.currencyShort}',
                                if (inside != null) t.includedInService(inside.name),
                              ].join('\n'),
                            ),
                            FutureBuilder<Map<String, ReviewSummary>>(
                              future: _ratings,
                              builder: (context, snap) {
                                final r = snap.data?['${s.id}'];
                                if (r == null) return const SizedBox.shrink();
                                return Padding(
                                  key: Key('service_rating_${s.id}'),
                                  padding: const EdgeInsets.only(top: 4),
                                  child: RatingSummary(
                                    average: r.average,
                                    count: r.count,
                                  ),
                                );
                              },
                            ),
                          ],
                        ),
                        isThreeLine: s.description != null,
                      ),
                    );
                  },
                ),
              ),
            ),
            SafeArea(
              top: false,
              child: Padding(
                padding: const EdgeInsets.fromLTRB(16, 8, 16, 16),
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    if (chosen.isNotEmpty)
                      Padding(
                        padding: const EdgeInsets.only(bottom: 8),
                        child: Row(
                          mainAxisAlignment: MainAxisAlignment.spaceBetween,
                          children: [
                            Text('${t.total}: ${t.minutesShort(minutes)}'),
                            Text(
                              '${total.toStringAsFixed(2)} ${t.currencyShort}',
                              key: const Key('selection_total'),
                              style: const TextStyle(
                                fontWeight: FontWeight.w700,
                              ),
                            ),
                          ],
                        ),
                      ),
                    FilledButton(
                      key: const Key('continue'),
                      onPressed: chosen.isEmpty
                          ? null
                          : () => _continue(chosen),
                      child: Text(
                        chosen.isEmpty ? t.selectServices : t.continueLabel,
                      ),
                    ),
                  ],
                ),
              ),
            ),
          ],
        );
      },
    );
  }
}

/// "Recommended for you": a few of the barber's services with the reason the server gave; a tap selects one.
class _RecommendedServices extends StatelessWidget {
  const _RecommendedServices({
    required this.picks,
    required this.selected,
    required this.onPick,
  });

  final List<Recommended<Service>> picks;
  final Set<int> selected;
  final ValueChanged<Service> onPick;

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    final scheme = Theme.of(context).colorScheme;
    return Column(
      key: const Key('recommended_services'),
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(16, 12, 16, 4),
          child: Text(
            t.recommendedForYou,
            style: Theme.of(context).textTheme.titleMedium
                ?.copyWith(fontWeight: FontWeight.w700),
          ),
        ),
        SizedBox(
          height: 112,
          child: ListView(
            scrollDirection: Axis.horizontal,
            padding: const EdgeInsets.symmetric(horizontal: 16),
            children: [
              for (final p in picks)
                Padding(
                  padding: const EdgeInsets.only(right: 10),
                  child: SizedBox(
                    width: 240,
                    child: Card(
                      key: Key('reco_service_${p.item.id}'),
                      clipBehavior: Clip.antiAlias,
                      child: InkWell(
                        onTap: () => onPick(p.item),
                        child: Padding(
                          padding: const EdgeInsets.all(12),
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Row(
                                children: [
                                  Icon(
                                    selected.contains(p.item.id)
                                        ? Icons.check_circle
                                        : Icons.content_cut,
                                    size: 16,
                                    color: scheme.primary,
                                  ),
                                  const SizedBox(width: 6),
                                  Expanded(
                                    child: Text(
                                      p.item.name,
                                      maxLines: 1,
                                      overflow: TextOverflow.ellipsis,
                                      style: const TextStyle(
                                        fontWeight: FontWeight.w700,
                                      ),
                                    ),
                                  ),
                                ],
                              ),
                              const SizedBox(height: 6),
                              Text(
                                p.reason,
                                key: Key('reco_service_reason_${p.item.id}'),
                                maxLines: 3,
                                overflow: TextOverflow.ellipsis,
                                style: TextStyle(
                                  color: scheme.primary,
                                  fontSize: 12,
                                  fontStyle: FontStyle.italic,
                                ),
                              ),
                            ],
                          ),
                        ),
                      ),
                    ),
                  ),
                ),
            ],
          ),
        ),
      ],
    );
  }
}
