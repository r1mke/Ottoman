import 'package:flutter/services.dart';

/// A number typed with the country code gets its "+" by itself: "38761..." becomes "+38761...".
class PhoneInputFormatter extends TextInputFormatter {
  const PhoneInputFormatter();

  @override
  TextEditingValue formatEditUpdate(
    TextEditingValue oldValue,
    TextEditingValue newValue,
  ) {
    if (!newValue.text.startsWith('387')) return newValue;
    final end = newValue.selection.end;
    return TextEditingValue(
      text: '+${newValue.text}',
      selection: TextSelection.collapsed(
        offset: end < 0 ? newValue.text.length + 1 : end + 1,
      ),
    );
  }
}
