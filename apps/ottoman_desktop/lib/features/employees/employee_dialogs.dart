import 'package:flutter/material.dart';
import 'package:ottoman_core/ottoman_core.dart';

import '../images/picture_editor.dart';
import 'affected_bookings_dialog.dart';

/// Create (no [employee]) or edit an employee.
class EmployeeDialog extends StatefulWidget {
  const EmployeeDialog({
    super.key,
    required this.catalog,
    this.employee,
    this.chooser = const FileImageChooser(),
    this.reservations,
  });

  final CatalogApi catalog;
  final Employee? employee;

  /// Lets the admin move or cancel bookings that block a deactivation.
  final ReservationsApi? reservations;
  final ImageChooser chooser;

  @override
  State<EmployeeDialog> createState() => _EmployeeDialogState();
}

class _EmployeeDialogState extends State<EmployeeDialog> {
  static List<EditablePicture> _pictures(String? url) => [
    if (url != null) EditablePicture('photo', url),
  ];

  final _form = GlobalKey<FormState>();
  late final _first = TextEditingController(text: widget.employee?.firstName);
  late final _last = TextEditingController(text: widget.employee?.lastName);
  late final _email = TextEditingController(text: widget.employee?.email);
  late final _phone = TextEditingController(text: widget.employee?.phone);
  late int? _titleId = widget.employee?.titleId;
  late final _address = TextEditingController(text: widget.employee?.address);
  late int? _cityId = widget.employee?.cityId;
  late String? _gender = widget.employee?.gender;
  late String? _photoUrl = widget.employee?.photoUrl;
  late final _bio = TextEditingController(text: widget.employee?.bio);
  final _password = TextEditingController();
  late bool _active = widget.employee?.isActive ?? true;
  bool _busy = false;
  String? _error;

  bool get _isNew => widget.employee == null;

  void _takePhoto(Employee e) {
    if (!mounted) return;
    setState(() => _photoUrl = e.photoUrl);
  }

  @override
  void dispose() {
    for (final c in [
      _first,
      _last,
      _email,
      _phone,
      _address,
      _bio,
      _password,
    ]) {
      c.dispose();
    }
    super.dispose();
  }

  /// Edit never asks for a password; this sets a new one on request, without the old one.
  Future<void> _changePassword() async {
    final employee = widget.employee!;
    final messenger = ScaffoldMessenger.of(context);
    final t = AppLocalizations.of(context);
    final done = await showSetPasswordDialog(
      context,
      name: '${employee.firstName} ${employee.lastName}',
      save: (pw) => widget.catalog.setEmployeePassword(employee.id, pw),
    );
    if (done) {
      messenger.showSnackBar(SnackBar(content: Text(t.setPasswordDone)));
    }
  }

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    String? nullIfEmpty(String s) => s.trim().isEmpty ? null : s.trim();
    try {
      if (_isNew) {
        await widget.catalog.createEmployee(
          firstName: _first.text.trim(),
          lastName: _last.text.trim(),
          email: _email.text.trim(),
          phone: nullIfEmpty(_phone.text),
          password: _password.text,
          titleId: _titleId!,
          gender: _gender,
          bio: nullIfEmpty(_bio.text),
          address: _address.text.trim(),
          cityId: _cityId,
        );
      } else {
        await widget.catalog.updateEmployee(
          widget.employee!.id,
          firstName: _first.text.trim(),
          lastName: _last.text.trim(),
          email: nullIfEmpty(_email.text),
          phone: nullIfEmpty(_phone.text),
          titleId: _titleId!,
          gender: _gender,
          bio: nullIfEmpty(_bio.text),
          isActive: _active,
          address: _address.text.trim(),
          cityId: _cityId,
        );
      }
      if (mounted) Navigator.pop(context, true);
    } on AppException catch (e) {
      if (mounted) setState(() => _error = e.detail);
      if (await _resolved(e) && mounted) {
        setState(() => _busy = false);
        return _save(); // all affected bookings handled: save the change again
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  /// A deactivation refused over future bookings: list them so each can be moved or cancelled.
  Future<bool> _resolved(AppException e) async {
    final clashes = BookingClash.fromError(e);
    final reservations = widget.reservations;
    if (clashes.isEmpty || reservations == null || !mounted) return false;
    return resolveAffectedBookings(
      context,
      catalog: widget.catalog,
      reservations: reservations,
      message: e.message,
      clashes: clashes,
      leavingEmployeeId: widget.employee?.id,
    );
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    return AlertDialog(
      title: DialogHeader(_isNew ? t.add : t.edit),
      content: SizedBox(
        width: 460,
        child: Form(
          key: _form,
          child: SingleChildScrollView(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                Row(
                  children: [
                    Expanded(
                      child: TextFormField(
                        key: const Key('emp_first'),
                        controller: _first,
                        maxLength: FieldLimits.personName,
                        decoration: InputDecoration(labelText: t.firstName),
                        validator: (v) => Validators.personName(t, v),
                      ),
                    ),
                    const SizedBox(width: 12),
                    Expanded(
                      child: TextFormField(
                        key: const Key('emp_last'),
                        controller: _last,
                        maxLength: FieldLimits.personName,
                        decoration: InputDecoration(labelText: t.lastName),
                        validator: (v) => Validators.personName(t, v),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 12),
                DropdownButtonFormField<String>(
                  key: const Key('emp_gender'),
                  initialValue: _gender,
                  isExpanded: true,
                  decoration: InputDecoration(labelText: t.gender),
                  items: [
                    DropdownMenuItem(value: 'Male', child: Text(t.genderMale)),
                    DropdownMenuItem(
                      value: 'Female',
                      child: Text(t.genderFemale),
                    ),
                  ],
                  // Needed to pick the default avatar; an older barber without one can still be edited.
                  validator: (v) =>
                      (_isNew && v == null) ? t.requiredField : null,
                  onChanged: (v) => setState(() => _gender = v),
                ),
                const SizedBox(height: 12),
                TextFormField(
                  key: const Key('emp_phone'),
                  controller: _phone,
                  keyboardType: TextInputType.phone,
                  inputFormatters: const [PhoneInputFormatter()],
                  maxLength: FieldLimits.phone,
                  decoration: InputDecoration(
                    labelText: t.phone,
                    counterText: '',
                  ),
                  validator: (v) => Validators.phone(t, v, required: true),
                ),
                const SizedBox(height: 12),
                AddressField(
                  fieldKey: const Key('emp_address'),
                  controller: _address,
                ),
                const SizedBox(height: 12),
                CityField(
                  fieldKey: const Key('emp_city'),
                  load: ReferenceListApi(
                    widget.catalog.api,
                    '/api/v1/cities',
                  ).all,
                  value: _cityId,
                  onChanged: (c) => _cityId = c.id,
                ),
                const SizedBox(height: 12),
                _TitleField(
                  catalog: widget.catalog,
                  value: _titleId,
                  onChanged: (v) => setState(() => _titleId = v),
                ),
                const SizedBox(height: 12),
                TextFormField(
                  key: const Key('emp_bio'),
                  controller: _bio,
                  decoration: InputDecoration(labelText: t.bio),
                  maxLines: 2,
                  maxLength: FieldLimits.bio,
                  validator: (v) => Validators.text(t, v, max: FieldLimits.bio),
                ),
                if (!_isNew) ...[
                  const SizedBox(height: 8),
                  PictureEditor(
                    key: const Key('employee_pictures'),
                    chooser: widget.chooser,
                    fallbackIcon: Icons.person_outline,
                    pictures: _pictures(_photoUrl),
                    onAdd: (img) async {
                      final e = await widget.catalog.setEmployeePhoto(
                        widget.employee!.id,
                        img.bytes,
                        img.name,
                      );
                      _takePhoto(e);
                      return _pictures(e.photoUrl);
                    },
                    onRemove: (_) async {
                      final e = await widget.catalog.clearEmployeePhoto(
                        widget.employee!.id,
                      );
                      _takePhoto(e);
                      return _pictures(e.photoUrl);
                    },
                  ),
                ],
                if (!_isNew)
                  SwitchListTile(
                    contentPadding: EdgeInsets.zero,
                    title: Text(t.active),
                    value: _active,
                    onChanged: (v) => setState(() => _active = v),
                  ),
                const SizedBox(height: 16),
                FormSectionTitle(t.loginDetails),
                TextFormField(
                  key: const Key('emp_email'),
                  controller: _email,
                  maxLength: FieldLimits.email,
                  keyboardType: TextInputType.emailAddress,
                  decoration: InputDecoration(
                    labelText: t.email,
                    counterText: '',
                  ),
                  validator: (v) => Validators.email(t, v),
                ),
                const SizedBox(height: 12),
                if (_isNew) ...[
                  TextFormField(
                    key: const Key('emp_password'),
                    controller: _password,
                    obscureText: true,
                    decoration: InputDecoration(
                      labelText: t.password,
                      helperText: t.passwordRules,
                      helperMaxLines: 2,
                    ),
                    validator: (v) => Validators.newPassword(t, v),
                  ),
                ],
                if (!_isNew)
                  ChangePasswordButton(
                    key: const Key('emp_change_password'),
                    onPressed: _busy ? null : _changePassword,
                  ),
                if (_error != null)
                  Align(
                    alignment: Alignment.centerLeft,
                    child: Padding(
                      padding: const EdgeInsets.only(top: 8),
                      child: Text(
                        _error!,
                        style: TextStyle(
                          color: Theme.of(context).colorScheme.error,
                        ),
                      ),
                    ),
                  ),
              ],
            ),
          ),
        ),
      ),
      actions: [
        TextButton(
          onPressed: _busy ? null : () => Navigator.pop(context),
          child: Text(t.cancel),
        ),
        FilledButton(
          key: const Key('emp_save'),
          style: FilledButton.styleFrom(minimumSize: const Size(120, 44)),
          onPressed: _busy ? null : _save,
          child: Text(t.save),
        ),
      ],
    );
  }
}

class AssignServicesDialog extends StatefulWidget {
  const AssignServicesDialog({
    super.key,
    required this.catalog,
    required this.employee,
  });

  final CatalogApi catalog;
  final Employee employee;

  @override
  State<AssignServicesDialog> createState() => _AssignServicesDialogState();
}

class _AssignServicesDialogState extends State<AssignServicesDialog> {
  late final Set<int> _selected = {...widget.employee.serviceIds};
  bool _busy = false;
  String? _error;

  Future<void> _save() async {
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await widget.catalog.setEmployeeServices(
        widget.employee.id,
        _selected.toList(),
      );
      if (mounted) Navigator.pop(context, true);
    } on AppException catch (e) {
      if (mounted) setState(() => _error = e.detail);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    return AlertDialog(
      title: DialogHeader('${t.services} — ${widget.employee.fullName}'),
      content: SizedBox(
        width: 420,
        height: 360,
        child: AsyncView<List<Service>>(
          load: widget.catalog.services,
          skeleton: const ListSkeleton(rows: 4, rowHeight: 48),
          builder: (context, services, _) => ListView(
            children: [
              for (final s in services)
                CheckboxListTile(
                  key: Key('assign_${s.id}'),
                  value: _selected.contains(s.id),
                  onChanged: (v) => setState(
                    () => v! ? _selected.add(s.id) : _selected.remove(s.id),
                  ),
                  title: Text(s.name),
                  subtitle: Text(
                    '${t.minutesShort(s.durationMinutes)} · ${s.price.toStringAsFixed(2)} ${t.currencyShort}',
                  ),
                ),
              if (_error != null)
                Text(
                  _error!,
                  style: TextStyle(color: Theme.of(context).colorScheme.error),
                ),
            ],
          ),
        ),
      ),
      actions: [
        TextButton(
          onPressed: _busy ? null : () => Navigator.pop(context),
          child: Text(t.cancel),
        ),
        FilledButton(
          key: const Key('assign_save'),
          style: FilledButton.styleFrom(minimumSize: const Size(120, 44)),
          onPressed: _busy ? null : _save,
          child: Text(t.save),
        ),
      ],
    );
  }
}

/// Edits the whole week. A day that is switched off is a day off (it is simply omitted on save).
class WorkingHoursDialog extends StatefulWidget {
  const WorkingHoursDialog({
    super.key,
    required this.catalog,
    required this.employee,
    this.reservations,
  });

  final CatalogApi catalog;
  final Employee employee;

  /// Lets the admin move or cancel bookings the new hours would no longer cover.
  final ReservationsApi? reservations;

  @override
  State<WorkingHoursDialog> createState() => _WorkingHoursDialogState();
}

class _DayRow {
  _DayRow(this.dayOfWeek, WorkingHours? h)
    : enabled = h != null,
      start = TextEditingController(text: h?.start ?? '09:00'),
      end = TextEditingController(text: h?.end ?? '17:00'),
      breakStart = TextEditingController(text: h?.breakStart ?? ''),
      breakEnd = TextEditingController(text: h?.breakEnd ?? '');

  final int dayOfWeek;
  bool enabled;
  final TextEditingController start, end, breakStart, breakEnd;

  void dispose() {
    for (final c in [start, end, breakStart, breakEnd]) {
      c.dispose();
    }
  }

  WorkingHours toModel() => WorkingHours(
    dayOfWeek: dayOfWeek,
    start: start.text.trim(),
    end: end.text.trim(),
    breakStart: breakStart.text.trim().isEmpty ? null : breakStart.text.trim(),
    breakEnd: breakEnd.text.trim().isEmpty ? null : breakEnd.text.trim(),
  );
}

class _WorkingHoursDialogState extends State<WorkingHoursDialog> {
  // Index = .NET DayOfWeek (0 = Sunday).
  static List<String> _dayNames(AppLocalizations t) => [
    t.daySunday,
    t.dayMonday,
    t.dayTuesday,
    t.dayWednesday,
    t.dayThursday,
    t.dayFriday,
    t.daySaturday,
  ];
  // Monday first in the UI; values match .NET DayOfWeek (0 = Sunday).
  static const _order = [1, 2, 3, 4, 5, 6, 0];

  List<_DayRow>? _rows;
  Object? _loadError;
  bool _busy = false;
  String? _error;

  @override
  void initState() {
    super.initState();
    widget.catalog
        .workingHours(widget.employee.id)
        .then((hours) {
          if (!mounted) return;
          setState(() {
            _rows = [
              for (final d in _order)
                _DayRow(d, hours.where((h) => h.dayOfWeek == d).firstOrNull),
            ];
          });
        })
        .catchError((Object e) {
          if (mounted) setState(() => _loadError = e);
        });
  }

  @override
  void dispose() {
    for (final r in _rows ?? const <_DayRow>[]) {
      r.dispose();
    }
    super.dispose();
  }

  Future<void> _save() async {
    final t = AppLocalizations.of(context);
    final names = _dayNames(t);
    for (final r in _rows!.where((r) => r.enabled)) {
      final problem = Validators.workingDay(
        t,
        start: r.start.text,
        end: r.end.text,
        breakStart: r.breakStart.text,
        breakEnd: r.breakEnd.text,
      );
      if (problem != null) {
        setState(() => _error = '${names[r.dayOfWeek]}: $problem');
        return; // nothing is sent
      }
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await widget.catalog.setWorkingHours(widget.employee.id, [
        for (final r in _rows!.where((r) => r.enabled)) r.toModel(),
      ]);
      if (mounted) Navigator.pop(context, true);
    } on AppException catch (e) {
      if (mounted) setState(() => _error = e.detail);
      final clashes = BookingClash.fromError(e);
      final reservations = widget.reservations;
      if (clashes.isNotEmpty && reservations != null && mounted) {
        final handled = await resolveAffectedBookings(
          context,
          catalog: widget.catalog,
          reservations: reservations,
          message: e.message,
          clashes: clashes,
        );
        if (handled && mounted) {
          setState(() => _busy = false);
          return _save(); // every affected booking was moved or cancelled
        }
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Widget _time(TextEditingController c, String label, {bool enabled = true}) =>
      SizedBox(
        width: 84,
        child: TextField(
          controller: c,
          enabled: enabled,
          maxLength: 5,
          decoration: InputDecoration(
            counterText: '',
            labelText: label,
            isDense: true,
            hintText: 'HH:mm',
          ),
        ),
      );

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    return AlertDialog(
      title: DialogHeader('${t.workingHours} — ${widget.employee.fullName}'),
      content: SizedBox(
        width: 640,
        height: 440,
        child: _loadError != null
            ? ErrorView(
                message: _loadError is AppException
                    ? (_loadError as AppException).message
                    : t.genericError,
              )
            : _rows == null
            ? const Center(child: CircularProgressIndicator())
            : ListView(
                children: [
                  for (final r in _rows!)
                    Padding(
                      padding: const EdgeInsets.symmetric(vertical: 4),
                      child: Row(
                        children: [
                          SizedBox(
                            width: 150,
                            child: Row(
                              children: [
                                Switch(
                                  key: Key('day_${r.dayOfWeek}'),
                                  value: r.enabled,
                                  onChanged: (v) =>
                                      setState(() => r.enabled = v),
                                ),
                                Expanded(
                                  child: Text(_dayNames(t)[r.dayOfWeek]),
                                ),
                              ],
                            ),
                          ),
                          if (!r.enabled)
                            Text(
                              t.dayOff,
                              style: TextStyle(
                                color: Theme.of(context)
                                    .colorScheme
                                    .onSurfaceVariant,
                              ),
                            )
                          else ...[
                            _time(r.start, t.from),
                            const SizedBox(width: 8),
                            _time(r.end, t.to),
                            const SizedBox(width: 16),
                            _time(
                              r.breakStart,
                              '${t.breakLabel} ${t.from.toLowerCase()}',
                            ),
                            const SizedBox(width: 8),
                            _time(
                              r.breakEnd,
                              '${t.breakLabel} ${t.to.toLowerCase()}',
                            ),
                          ],
                        ],
                      ),
                    ),
                  if (_error != null)
                    Padding(
                      padding: const EdgeInsets.only(top: 8),
                      child: Text(
                        _error!,
                        style: TextStyle(
                          color: Theme.of(context).colorScheme.error,
                        ),
                      ),
                    ),
                ],
              ),
      ),
      actions: [
        TextButton(
          onPressed: _busy ? null : () => Navigator.pop(context),
          child: Text(t.cancel),
        ),
        FilledButton(
          key: const Key('hours_save'),
          style: FilledButton.styleFrom(minimumSize: const Size(120, 44)),
          onPressed: (_busy || _rows == null) ? null : _save,
          child: Text(t.save),
        ),
      ],
    );
  }
}

/// The title of a barber: a drop-down over the shared list, by id (the server refuses a title that is not on it). The
/// last entry opens the list editor, so a new title can be added (or an unused one removed) without leaving the form.
class _TitleField extends StatefulWidget {
  const _TitleField({
    required this.catalog,
    required this.value,
    required this.onChanged,
  });

  final CatalogApi catalog;
  final int? value;
  final ValueChanged<int> onChanged;

  @override
  State<_TitleField> createState() => _TitleFieldState();
}

class _TitleFieldState extends State<_TitleField> {
  static const _manage = -1;

  late Future<List<EmployeeTitle>> _titles = widget.catalog.employeeTitles();

  Future<void> _openManager() async {
    final added = await showDialog<int>(
      context: context,
      builder: (_) => TitleListDialog(catalog: widget.catalog),
    );
    if (!mounted) return;
    final fresh = widget.catalog.employeeTitles();
    setState(() {
      _titles = fresh;
    });
    if (added != null) widget.onChanged(added);
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    return FutureBuilder<List<EmployeeTitle>>(
      future: _titles,
      builder: (context, snap) {
        final titles = snap.data ?? const <EmployeeTitle>[];
        final selected = titles.any((x) => x.id == widget.value)
            ? widget.value
            : null;
        // A new key per value rebuilds the field: initialValue is only read when the field is created.
        return KeyedSubtree(
          key: ValueKey('${selected}_${titles.length}'),
          child: DropdownButtonFormField<int>(
            key: const Key('emp_title'),
            initialValue: selected,
            isExpanded: true,
            decoration: InputDecoration(labelText: t.title),
            items: [
              for (final x in titles)
                DropdownMenuItem(value: x.id, child: Text(x.name)),
              DropdownMenuItem(
                value: _manage,
                child: Row(
                  children: [
                    const Icon(Icons.edit_outlined, size: 18),
                    const SizedBox(width: 8),
                    Text(
                      t.manageTitles,
                      style: const TextStyle(fontWeight: FontWeight.w700),
                    ),
                  ],
                ),
              ),
            ],
            validator: (v) =>
                (v == null || v == _manage) ? t.requiredField : null,
            onChanged: (v) {
              if (v == _manage) {
                _openManager();
              } else if (v != null) {
                widget.onChanged(v);
              }
            },
          ),
        );
      },
    );
  }
}

/// A short list of names the admin keeps (barber titles, service categories).
class NameList {
  /// The list behind one of the server's reference endpoints.
  factory NameList.reference(
    ReferenceListApi api, {
    required String title,
    required String newLabel,
    required String inUseHint,
  }) => NameList(
    title: title,
    newLabel: newLabel,
    inUseHint: inUseHint,
    load: () async => [
      for (final x in await api.all()) (id: x.id, name: x.name, inUse: x.inUse),
    ],
    add: (name) async => (await api.add(name)).id,
    rename: api.rename,
    delete: api.delete,
  );

  const NameList({
    required this.title,
    required this.newLabel,
    required this.inUseHint,
    required this.load,
    required this.add,
    required this.rename,
    required this.delete,
  });

  final String title;
  final String newLabel;
  final String inUseHint;
  final Future<List<({int id, String name, int inUse})>> Function() load;

  /// Returns the id of the new entry.
  final Future<int> Function(String name) add;
  final Future<void> Function(int id, String name) rename;
  final Future<void> Function(int id) delete;
}

/// Add, rename and remove entries of a [NameList] (barber titles unless another list is given). Pops with the id of
/// the entry added last, so the form can select it.
class TitleListDialog extends StatefulWidget {
  const TitleListDialog({super.key, this.catalog, this.list})
    : assert(catalog != null || list != null);

  /// Needed only for the titles list (no [list] given).
  final CatalogApi? catalog;
  final NameList Function(AppLocalizations t)? list;

  @override
  State<TitleListDialog> createState() => _TitleListDialogState();
}

class _TitleListDialogState extends State<TitleListDialog> {
  final _name = TextEditingController();
  List<({int id, String name, int inUse})>? _titles;
  int? _lastAdded;
  String? _error;
  bool _busy = false;

  NameList? _source;

  NameList _titleList(AppLocalizations t) => NameList(
    title: t.manageTitles,
    newLabel: t.newTitle,
    inUseHint: t.titleInUseHint,
    load: () async => [
      for (final x in await widget.catalog!.employeeTitles())
        (id: x.id, name: x.name, inUse: x.inUse),
    ],
    add: (name) async => (await widget.catalog!.addEmployeeTitle(name)).id,
    rename: (id, name) => widget.catalog!.updateEmployeeTitle(id, name),
    delete: (id) => widget.catalog!.deleteEmployeeTitle(id),
  );

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    if (_source != null) return;
    final t = AppLocalizations.of(context);
    _source = widget.list?.call(t) ?? _titleList(t);
    _reload();
  }

  @override
  void dispose() {
    _name.dispose();
    super.dispose();
  }

  Future<void> _reload() async {
    try {
      final titles = await _source!.load();
      if (mounted) setState(() => _titles = titles);
    } on AppException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Future<void> _run(Future<void> Function() action) async {
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await action();
      await _reload();
    } on AppException catch (e) {
      if (mounted) setState(() => _error = e.detail);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _add() async {
    final name = _name.text.trim();
    if (name.isEmpty) return;
    await _run(() async {
      _lastAdded = await _source!.add(name);
      _name.clear();
    });
  }

  Future<void> _rename(({int id, String name, int inUse}) x) async {
    final name = await showDialog<String>(
      context: context,
      builder: (_) => _RenameTitleDialog(current: x.name),
    );
    final clean = name?.trim() ?? '';
    if (clean.isEmpty || clean == x.name || !mounted) return;
    await _run(() => _source!.rename(x.id, clean));
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    final titles = _titles;
    return AlertDialog(
      title: DialogHeader(_source!.title),
      content: SizedBox(
        width: 440,
        height: 420,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Expanded(
                  child: TextField(
                    key: const Key('title_new'),
                    controller: _name,
                    maxLength: FieldLimits.shortName,
                    buildCounter: (
                      _, {
                      required currentLength,
                      required isFocused,
                      maxLength,
                    }) => null,
                    decoration: InputDecoration(labelText: _source!.newLabel),
                    onSubmitted: (_) => _busy ? null : _add(),
                  ),
                ),
                const SizedBox(width: 8),
                FilledButton.icon(
                  key: const Key('title_add'),
                  onPressed: _busy ? null : _add,
                  icon: const Icon(Icons.add),
                  label: Text(t.add),
                ),
              ],
            ),
            if (_error != null)
              Padding(
                padding: const EdgeInsets.only(top: 8),
                child: Text(
                  _error!,
                  key: const Key('title_error'),
                  style: TextStyle(color: Theme.of(context).colorScheme.error),
                ),
              ),
            const SizedBox(height: 8),
            Expanded(
              child: titles == null
                  ? const Center(child: CircularProgressIndicator())
                  : ListView(
                      children: [
                        for (final x in titles)
                          ListTile(
                            key: Key('title_${x.id}'),
                            dense: true,
                            title: Text(x.name),
                            subtitle: x.inUse > 0
                                ? Text(t.titleUsedBy(x.inUse))
                                : null,
                            trailing: Row(
                              mainAxisSize: MainAxisSize.min,
                              children: [
                                IconButton(
                                  key: Key('title_edit_${x.id}'),
                                  tooltip: t.renameTitle,
                                  icon: const Icon(Icons.edit_outlined),
                                  onPressed: _busy ? null : () => _rename(x),
                                ),
                                IconButton(
                                  key: Key('title_delete_${x.id}'),
                                  tooltip: x.inUse > 0
                                      ? _source!.inUseHint
                                      : t.delete,
                                  icon: const Icon(Icons.delete_outline),
                                  onPressed: _busy || x.inUse > 0
                                      ? null
                                      : () async {
                                          final ok = await confirmAction(
                                            context,
                                            title: t.delete,
                                            message: t.confirmDeleteNamed(
                                              x.name,
                                            ),
                                            confirmLabel: t.delete,
                                          );
                                          if (!ok) return;
                                          await _run(
                                            () => _source!.delete(x.id),
                                          );
                                        },
                                ),
                              ],
                            ),
                          ),
                      ],
                    ),
            ),
          ],
        ),
      ),
      actions: [
        FilledButton(
          key: const Key('titles_done'),
          onPressed: () => Navigator.pop(context, _lastAdded),
          child: Text(t.close),
        ),
      ],
    );
  }
}

/// Asks for the new name of a title. Owns its text field, so nothing is disposed while the dialog animates out.
class _RenameTitleDialog extends StatefulWidget {
  const _RenameTitleDialog({required this.current});

  final String current;

  @override
  State<_RenameTitleDialog> createState() => _RenameTitleDialogState();
}

class _RenameTitleDialogState extends State<_RenameTitleDialog> {
  late final _field = TextEditingController(text: widget.current);

  @override
  void dispose() {
    _field.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    return AlertDialog(
      title: DialogHeader(t.renameTitle),
      content: SizedBox(
        width: 360,
        child: TextField(
          key: const Key('title_rename_field'),
          controller: _field,
          maxLength: FieldLimits.shortName,
          autofocus: true,
          decoration: InputDecoration(labelText: t.titleName),
          onSubmitted: (v) => Navigator.pop(context, v),
        ),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.pop(context),
          child: Text(t.cancel),
        ),
        FilledButton(
          key: const Key('title_rename_save'),
          onPressed: () => Navigator.pop(context, _field.text),
          child: Text(t.save),
        ),
      ],
    );
  }
}
