import 'package:flutter/material.dart';
import 'package:ottoman_core/ottoman_core.dart';

import '../services/pricelist_tab.dart';
import 'recommended_mark.dart';
import 'service_picker_tab.dart';

/// Step 1 of booking (as in the topic application): choose a barber. Step 2 is one or more of that barber's services,
/// step 3 the time.
class EmployeesTab extends StatefulWidget {
  const EmployeesTab({
    super.key,
    required this.catalog,
    required this.reservations,
    required this.reviews,
    required this.recommendations,
    required this.onBooked,
  });

  final CatalogApi catalog;
  final ReservationsApi reservations;
  final ReviewsApi reviews;
  final RecommendationsApi recommendations;

  /// Called after a successful booking so other tabs can refresh.
  final VoidCallback onBooked;

  @override
  State<EmployeesTab> createState() => _EmployeesTabState();
}

class _EmployeesTabState extends State<EmployeesTab> {
  CatalogApi get catalog => widget.catalog;
  ReservationsApi get reservations => widget.reservations;
  VoidCallback get onBooked => widget.onBooked;

  // Ratings and suggestions are decoration: a failure must not break the list, so errors become "nothing to show".
  late final Future<Map<String, ReviewSummary>> _ratings = widget.reviews
      .summary(ReviewTarget.employee)
      .catchError((_) => <String, ReviewSummary>{});

  /// Barber id to the reason the server gave for suggesting them.
  late final Future<Map<String, String>> _reasons = widget.recommendations
      .employees()
      .then((picks) => {for (final p in picks) p.item.id: p.reason})
      .catchError((_) => <String, String>{});

  /// Step 2: the services of this barber.
  void _open(BuildContext context, Employee employee) =>
      Navigator.of(context).push(
        MaterialPageRoute<void>(
          builder: (context) => Scaffold(
            appBar: AppBar(title: Text(employee.fullName)),
            body: ServicePickerTab(
              catalog: catalog,
              reservations: reservations,
              reviews: widget.reviews,
              recommendations: widget.recommendations,
              employee: employee,
              onBooked: onBooked,
            ),
          ),
        ),
      );

  /// The whole price list, for a client who first wants to see what the salon offers.
  void _openPricelist(BuildContext context) {
    final t = AppLocalizations.of(context);
    Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => Scaffold(
          appBar: AppBar(title: Text(t.pricelist)),
          body: PricelistTab(catalog: catalog),
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    return AsyncView<List<Employee>>(
      load: () => catalog.employees(),
      skeleton: const _EmployeeGridSkeleton(),
      isEmpty: (e) => e.isEmpty,
      emptyMessage: t.noBarbers,
      builder: (context, employees, reload) => RefreshIndicator(
        onRefresh: reload,
        child: CustomScrollView(
          slivers: [
            SliverToBoxAdapter(
              child: Padding(
                padding: const EdgeInsets.fromLTRB(16, 16, 16, 8),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      t.chooseEmployee,
                      style: Theme.of(context).textTheme.headlineSmall
                          ?.copyWith(fontWeight: FontWeight.w700),
                    ),
                    const SizedBox(height: 4),
                    Text(
                      t.chooseEmployeeHint,
                      style: TextStyle(
                        color: Theme.of(context).colorScheme.onSurfaceVariant,
                      ),
                    ),
                    TextButton.icon(
                      key: const Key('open_pricelist'),
                      style: TextButton.styleFrom(padding: EdgeInsets.zero),
                      onPressed: () => _openPricelist(context),
                      icon: const Icon(Icons.list_alt_outlined, size: 18),
                      label: Text(t.pricelist),
                    ),
                  ],
                ),
              ),
            ),
            SliverPadding(
              padding: const EdgeInsets.all(16),
              sliver: SliverGrid.builder(
                // A fixed height, not an aspect ratio: with a ratio the cell gets shorter on a narrow phone (360 dp) while its
                // content (photo, name, title, rating, two lines of text) stays the same size, and the card overflowed.
                gridDelegate: const SliverGridDelegateWithFixedCrossAxisCount(
                  crossAxisCount: 2,
                  mainAxisSpacing: 12,
                  crossAxisSpacing: 12,
                  mainAxisExtent: 300,
                ),
                itemCount: employees.length,
                itemBuilder: (context, i) =>
                    FutureBuilder<Map<String, ReviewSummary>>(
                      future: _ratings,
                      builder: (context, ratings) =>
                          FutureBuilder<Map<String, String>>(
                            future: _reasons,
                            builder: (context, reasons) => _EmployeeCard(
                              employee: employees[i],
                              rating: ratings.data?[employees[i].id],
                              reason: reasons.data?[employees[i].id],
                              onTap: () => _open(context, employees[i]),
                            ),
                          ),
                    ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _EmployeeCard extends StatelessWidget {
  const _EmployeeCard({
    required this.employee,
    required this.onTap,
    this.rating,
    this.reason,
  });

  final Employee employee;
  final ReviewSummary? rating;

  /// Why this barber is suggested to the signed-in client; null when they are not.
  final String? reason;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final scheme = Theme.of(context).colorScheme;
    return Card(
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        key: Key('employee_${employee.id}'),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(12),
          child: Column(
            mainAxisAlignment: MainAxisAlignment.center,
            children: [
              PersonAvatar(
                radius: 40,
                photoUrl: employee.photoUrl,
                gender: employee.gender,
                seed: employee.id,
              ),
              const SizedBox(height: 12),
              Text(
                employee.fullName,
                maxLines: 2,
                overflow: TextOverflow.ellipsis,
                textAlign: TextAlign.center,
                style: const TextStyle(
                  fontWeight: FontWeight.w700,
                  fontSize: 16,
                ),
              ),
              const SizedBox(height: 2),
              Text(
                employee.title,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: TextStyle(color: scheme.onSurfaceVariant, fontSize: 12),
              ),
              if (rating != null)
                Padding(
                  padding: const EdgeInsets.only(top: 4),
                  child: RatingSummary(
                    average: rating!.average,
                    count: rating!.count,
                  ),
                ),
              if (reason != null)
                RecommendedMark(
                  key: Key('reco_employee_${employee.id}'),
                  reason: reason!,
                  centered: true,
                )
              else if (employee.bio != null) ...[
                const SizedBox(height: 6),
                Text(
                  employee.bio!,
                  maxLines: 2,
                  overflow: TextOverflow.ellipsis,
                  textAlign: TextAlign.center,
                  style: const TextStyle(
                    fontStyle: FontStyle.italic,
                    fontSize: 12,
                  ),
                ),
              ],
            ],
          ),
        ),
      ),
    );
  }
}

class _EmployeeGridSkeleton extends StatelessWidget {
  const _EmployeeGridSkeleton();

  @override
  Widget build(BuildContext context) => GridView.count(
    physics: const NeverScrollableScrollPhysics(),
    padding: const EdgeInsets.all(16),
    crossAxisCount: 2,
    mainAxisSpacing: 12,
    crossAxisSpacing: 12,
    childAspectRatio: 0.85, // placeholders only: no content to overflow
    children: List.generate(4, (_) => const SkeletonBox(radius: 12)),
  );
}
