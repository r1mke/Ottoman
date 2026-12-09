import 'package:flutter/material.dart';
import 'package:ottoman_core/ottoman_core.dart';

import '../../widgets/account_lock.dart';
import '../../widgets/list_search_field.dart';
import 'affected_bookings_dialog.dart';
import 'employee_dialogs.dart';
import 'time_off_dialog.dart';

/// Admin: staff list with edit, service assignment and working-hours actions.
class EmployeesPage extends StatefulWidget {
  const EmployeesPage({super.key, required this.catalog, this.reservations});

  final CatalogApi catalog;

  /// For moving or cancelling bookings that block a change of hours or a deactivation.
  final ReservationsApi? reservations;

  @override
  State<EmployeesPage> createState() => _EmployeesPageState();
}

class _EmployeesPageState extends State<EmployeesPage> {
  int _version = 0;
  String _query = '';

  void _refresh() => setState(() => _version++);

  Future<void> _open(Widget dialog) async {
    await showDialog<bool>(context: context, builder: (_) => dialog);
    // A picture change is saved immediately, so refresh even when the dialog was only closed.
    if (mounted) _refresh();
  }

  Future<void> _unlock(Employee e) async {
    final unlocked = await unlockAccount(
      context,
      name: e.fullName,
      unlock: () => widget.catalog.unlockEmployee(e.id),
    );
    if (unlocked && mounted) _refresh();
  }

  /// Same icon as in the services list.
  Future<void> _toggle(Employee e) => _change(
    e.id,
    () => widget.catalog.updateEmployee(
      e.id,
      firstName: e.firstName,
      lastName: e.lastName,
      // An account made before the phone was required has none: sending nothing keeps it as it is.
      phone: (e.phone?.isEmpty ?? true) ? null : e.phone,
      titleId: e.titleId!,
      bio: e.bio,
      isActive: !e.isActive,
    ),
  );

  Future<void> _delete(Employee e) async {
    final t = AppLocalizations.of(context);
    final ok = await confirmAction(
      context,
      title: t.deleteEmployeeTitle,
      message: t.deleteEmployeeConfirm(e.fullName),
      confirmLabel: t.delete,
    );
    if (ok && mounted) {
      await _change(e.id, () => widget.catalog.deleteEmployee(e.id));
    }
  }

  /// Runs a change; one blocked by future bookings lists them and is repeated once they are handled.
  Future<void> _change(
    String employeeId,
    Future<Object?> Function() action,
  ) async {
    try {
      await action();
      if (mounted) _refresh();
    } on AppException catch (error) {
      if (!mounted) return;
      final clashes = BookingClash.fromError(error);
      final reservations = widget.reservations;
      if (clashes.isNotEmpty && reservations != null) {
        final handled = await resolveAffectedBookings(
          context,
          catalog: widget.catalog,
          reservations: reservations,
          message: error.message,
          clashes: clashes,
          leavingEmployeeId: employeeId,
        );
        if (handled && mounted) return _change(employeeId, action);
        return;
      }
      ScaffoldMessenger.of(context)
          .showSnackBar(SnackBar(content: Text(error.detail)));
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    return Padding(
      padding: const EdgeInsets.fromLTRB(32, 0, 32, 24),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              ListSearchField(
                fieldKey: const Key('employee_search'),
                hint: t.employeeSearchHint,
                onSearch: (q) => setState(() => _query = q),
              ),
              const Spacer(),
              FilledButton.icon(
                key: const Key('add_employee'),
                style: FilledButton.styleFrom(minimumSize: const Size(140, 44)),
                onPressed: () => _open(EmployeeDialog(catalog: widget.catalog)),
                icon: const Icon(Icons.add),
                label: Text(t.add),
              ),
            ],
          ),
          const SizedBox(height: 16),
          Expanded(
            child: AsyncView<List<Employee>>(
              key: ValueKey('$_version-$_query'),
              load: () => widget.catalog.employees(
                includeInactive: true,
                search: _query,
              ),
              skeleton: const ListSkeleton(),
              isEmpty: (e) => e.isEmpty,
              builder: (context, employees, _) => ListView.separated(
                itemCount: employees.length,
                separatorBuilder: (_, _) => const SizedBox(height: 8),
                itemBuilder: (context, i) {
                  final e = employees[i];
                  return Card(
                    child: ListTile(
                      key: Key('employee_row_${e.id}'),
                      leading: PersonAvatar(
                        photoUrl: e.photoUrl,
                        gender: e.gender,
                        seed: e.id,
                      ),
                      title: Text(
                        e.fullName,
                        style: const TextStyle(fontWeight: FontWeight.w700),
                      ),
                      subtitle: Text('${e.title} · ${e.email ?? ''}'),
                      trailing: Row(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          if (e.lockedUntilUtc != null) ...[
                            LockedChip(
                              key: Key('employee_locked_${e.id}'),
                              until: e.lockedUntilUtc!,
                            ),
                            const SizedBox(width: 6),
                            UnlockButton(
                              key: Key('employee_unlock_${e.id}'),
                              onPressed: () => _unlock(e),
                            ),
                            const SizedBox(width: 6),
                          ],
                          Chip(label: Text(e.isActive ? t.active : t.inactive)),
                          IconButton(
                            tooltip: t.edit,
                            icon: const Icon(Icons.edit_outlined),
                            onPressed: () => _open(
                              EmployeeDialog(
                                catalog: widget.catalog,
                                employee: e,
                                reservations: widget.reservations,
                              ),
                            ),
                          ),
                          IconButton(
                            key: Key('toggle_employee_${e.id}'),
                            tooltip: e.isActive ? t.deactivate : t.active,
                            icon: Icon(
                              e.isActive
                                  ? Icons.visibility_off_outlined
                                  : Icons.visibility_outlined,
                            ),
                            onPressed: () => _toggle(e),
                          ),
                          IconButton(
                            key: Key('delete_employee_${e.id}'),
                            tooltip: t.delete,
                            icon: const Icon(Icons.delete_outline),
                            onPressed: () => _delete(e),
                          ),
                          IconButton(
                            key: Key('assign_btn_${e.id}'),
                            tooltip: t.services,
                            icon: const Icon(Icons.list_alt_outlined),
                            onPressed: () => _open(
                              AssignServicesDialog(
                                catalog: widget.catalog,
                                employee: e,
                              ),
                            ),
                          ),
                          IconButton(
                            key: Key('timeoff_btn_${e.id}'),
                            tooltip: t.timeOff,
                            icon: const Icon(Icons.event_busy_outlined),
                            onPressed: () => _open(
                              TimeOffDialog(
                                catalog: widget.catalog,
                                employee: e,
                                reservations: widget.reservations,
                              ),
                            ),
                          ),
                          IconButton(
                            tooltip: t.workingHours,
                            icon: const Icon(Icons.schedule_outlined),
                            onPressed: () => _open(
                              WorkingHoursDialog(
                                catalog: widget.catalog,
                                employee: e,
                                reservations: widget.reservations,
                              ),
                            ),
                          ),
                        ],
                      ),
                    ),
                  );
                },
              ),
            ),
          ),
        ],
      ),
    );
  }
}
