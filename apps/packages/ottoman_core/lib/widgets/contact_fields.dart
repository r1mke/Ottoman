import 'package:flutter/material.dart';

import '../catalog/reference_list.dart';
import '../l10n/app_localizations.dart';
import '../validation/field_limits.dart';
import '../validation/validators.dart';

/// Street and number. Required wherever it is shown.
class AddressField extends StatelessWidget {
  const AddressField({
    super.key,
    required this.controller,
    this.fieldKey,
    this.label,
    this.onChanged,
  });

  final TextEditingController controller;
  final Key? fieldKey;
  final String? label;
  final ValueChanged<String>? onChanged;

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    return TextFormField(
      key: fieldKey,
      controller: controller,
      maxLength: FieldLimits.deliveryAddressMax,
      textInputAction: TextInputAction.next,
      decoration: InputDecoration(
        labelText: label ?? t.address,
        counterText: '',
      ),
      onChanged: onChanged,
      validator: (v) => Validators.address(t, v),
    );
  }
}

/// The city, picked from the server's list and never typed.
class CityField extends StatefulWidget {
  const CityField({
    super.key,
    required this.load,
    required this.value,
    required this.onChanged,
    this.fieldKey,
    this.label,
  });

  final Future<List<ReferenceEntry>> Function() load;

  /// The id of the chosen city, if any.
  final int? value;
  final ValueChanged<ReferenceEntry> onChanged;
  final Key? fieldKey;
  final String? label;

  @override
  State<CityField> createState() => _CityFieldState();
}

class _CityFieldState extends State<CityField> {
  late Future<List<ReferenceEntry>> _cities = widget.load();

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    return FutureBuilder<List<ReferenceEntry>>(
      future: _cities,
      builder: (context, snap) {
        if (snap.hasError) {
          return Row(
            children: [
              Expanded(child: Text(t.citiesNotLoaded)),
              TextButton(
                onPressed: () => setState(() => _cities = widget.load()),
                child: Text(t.retry),
              ),
            ],
          );
        }
        final cities = snap.data;
        if (cities == null) return const LinearProgressIndicator();
        if (cities.isEmpty) return Text(t.noCities);
        return DropdownButtonFormField<int>(
          key: widget.fieldKey,
          initialValue: cities.any((c) => c.id == widget.value)
              ? widget.value
              : null,
          isExpanded: true,
          decoration: InputDecoration(labelText: widget.label ?? t.city),
          items: [
            for (final c in cities)
              DropdownMenuItem(value: c.id, child: Text(c.name)),
          ],
          onChanged: (id) =>
              widget.onChanged(cities.firstWhere((c) => c.id == id)),
          validator: (id) => id == null ? t.cityRequired : null,
        );
      },
    );
  }
}
