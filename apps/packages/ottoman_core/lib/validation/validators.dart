import '../l10n/app_localizations.dart';
import 'field_limits.dart';

/// Input rules for forms. Each returns the message to show under the field, or null when the value is fine.
/// The messages say what is expected ("u formatu ..."), so a person can correct the input without guessing.
/// The server checks the same rules again (with the same limits, see [FieldLimits]); these only save a round trip.
/// Lengths are counted as the server counts them (UTF-16 code units, Dart's String.length), so an emoji counts twice.
abstract final class Validators {
  static final _email = RegExp(
    r'^[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(\.[A-Za-z0-9\-]+)*\.[A-Za-z]{2,}$',
  );
  static final _phoneChars = RegExp(r'^\+?[0-9 /().\-]+$');
  // National number after 0 / +387 / 00387: mobile 060-067 (+ 6 digits), landline area codes 03x, 049, 05x (+ 6).
  static final _bosnianPhone = RegExp(
    r'^(?:\+387|00387|0)(?:6[0-7]\d{6,7}|(?:3\d|49|5\d)\d{6})$',
  );
  static final _money = RegExp(r'^\d{1,6}([.,]\d{1,2})?$');

  static String? required(AppLocalizations t, String? v) =>
      (v == null || v.trim().isEmpty) ? t.requiredField : null;

  /// Free text of at most [max] characters after trimming (what is sent); empty is fine unless [required].
  static String? text(
    AppLocalizations t,
    String? v, {
    required int max,
    bool required = false,
  }) {
    final s = (v ?? '').trim();
    if (s.isEmpty) return required ? t.requiredField : null;
    return s.length <= max ? null : t.tooLong(max);
  }

  static String? email(AppLocalizations t, String? v) {
    final s = (v ?? '').trim();
    if (s.isEmpty) return t.requiredField;
    return s.length <= FieldLimits.email && _email.hasMatch(s)
        ? null
        : t.invalidEmail;
  }

  /// Street and number, as the server's DeliveryRules.AddressProblem asks.
  static String? address(AppLocalizations t, String? v) =>
      (v ?? '').trim().length < FieldLimits.deliveryAddressMin
      ? t.addressRequired
      : text(t, v, max: FieldLimits.deliveryAddressMax);

  /// Optional unless [required]. A Bosnian number (mobile 06x or landline), as 061 123 456 or +387 61 123 456;
  /// spaces, dashes, slashes and brackets are allowed as separators.
  static String? phone(AppLocalizations t, String? v, {bool required = false}) {
    final s = (v ?? '').trim();
    if (s.isEmpty) return required ? t.requiredField : null;
    final compact = s.replaceAll(RegExp(r'[ /().\-]'), '');
    return s.length <= FieldLimits.phone &&
            _phoneChars.hasMatch(s) &&
            _bosnianPhone.hasMatch(compact)
        ? null
        : t.invalidPhone;
  }

  /// A first or last name: required, at most [FieldLimits.personName] characters (the server's rule).
  static String? personName(AppLocalizations t, String? v) =>
      text(t, v, max: FieldLimits.personName, required: true) ??
      (RegExp(r'[\n\r\t]').hasMatch(v ?? '') ? t.nameOneLine : null);

  /// A service duration in minutes: from 5 to 480, in steps of 5 (the server's rule and the database check).
  static String? duration(AppLocalizations t, String? v) =>
      wholeNumber(
        t,
        v,
        min: FieldLimits.serviceMinutesMin,
        max: FieldLimits.serviceMinutesMax,
      ) ??
      (int.parse(v!.trim()) % FieldLimits.serviceMinutesStep == 0
          ? null
          : t.durationStepError);

  /// A price: more than 0, at most [max], with at most two decimals; comma or dot as the separator.
  static String? price(AppLocalizations t, String? v, {double max = 10000}) {
    final s = (v ?? '').trim();
    if (s.isEmpty) return t.requiredField;
    if (!_money.hasMatch(s)) return t.invalidPrice;
    final n = double.parse(s.replaceAll(',', '.'));
    return n > 0 && n <= max ? null : t.invalidPrice;
  }

  static String? wholeNumber(
    AppLocalizations t,
    String? v, {
    int min = 0,
    int max = 1000000,
  }) {
    final s = (v ?? '').trim();
    if (s.isEmpty) return t.requiredField;
    final n = int.tryParse(s);
    return n != null && n >= min && n <= max
        ? null
        : t.invalidWholeNumber(min, max);
  }

  /// An optional web address: empty is fine, otherwise a full http(s) link with a host.
  static String? url(AppLocalizations t, String? v) {
    final s = (v ?? '').trim();
    if (s.isEmpty) return null;
    final uri = Uri.tryParse(s);
    return uri != null &&
            uri.hasAuthority &&
            (uri.scheme == 'http' || uri.scheme == 'https')
        ? null
        : t.invalidUrl;
  }

  static final _hhmm = RegExp(r'^([01]\d|2[0-3]):[0-5]\d$');

  /// One day of a barber's working hours, as the server checks it: "HH:mm" times, the end after the start, and a
  /// break (both ends or neither) inside the day. Break fields may be empty. (The server also keeps hours inside
  /// the salon's opening time and on its time grid.)
  static String? workingDay(
    AppLocalizations t, {
    required String start,
    required String end,
    String breakStart = '',
    String breakEnd = '',
  }) {
    final s = start.trim(), e = end.trim();
    final bs = breakStart.trim(), be = breakEnd.trim();
    bool bad(String v) => !_hhmm.hasMatch(v);
    if (bad(s) ||
        bad(e) ||
        (bs.isNotEmpty && bad(bs)) ||
        (be.isNotEmpty && bad(be))) {
      return t.invalidTimeOfDay;
    }
    // "HH:mm" strings of equal length compare in time order.
    if (e.compareTo(s) <= 0) return t.workDayEndBeforeStart;
    if (bs.isEmpty != be.isEmpty) return t.breakIncomplete;
    if (bs.isNotEmpty) {
      if (be.compareTo(bs) <= 0) return t.breakBackwards;
      if (bs.compareTo(s) < 0 || be.compareTo(e) > 0) {
        return t.breakOutsideWorkDay;
      }
    }
    return null;
  }

  /// The password policy of the server: 8 to 128 characters with an upper and a lower case letter, a digit and a symbol.
  static String? newPassword(AppLocalizations t, String? v) {
    final s = v ?? '';
    if (s.isEmpty) return t.requiredField;
    if (s.length > FieldLimits.passwordMax) {
      return t.tooLong(FieldLimits.passwordMax);
    }
    final ok =
        s.length >= FieldLimits.passwordMin &&
        s.contains(RegExp(r'[A-Z]')) &&
        s.contains(RegExp(r'[a-z]')) &&
        s.contains(RegExp(r'\d')) &&
        s.contains(RegExp(r'[^A-Za-z0-9]'));
    return ok ? null : t.passwordRules;
  }
}
