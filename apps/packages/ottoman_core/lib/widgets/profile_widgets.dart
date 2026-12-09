import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../auth/auth_controller.dart';
import '../l10n/app_localizations.dart';
import '../network/app_exception.dart';
import '../validation/field_limits.dart';
import '../validation/phone_input_formatter.dart';
import '../validation/validators.dart';
import 'contact_fields.dart';
import 'dialog_actions.dart';
import 'dialog_header.dart';
import 'sign_in_section.dart';

/// The signed-in person's own details (name, phone) and, under them, the sign-in details.
/// Shared by the mobile and the desktop app; the e-mail is shown but cannot be changed here.
class ProfileForm extends StatefulWidget {
  const ProfileForm({super.key, required this.auth, this.photoSection});

  final AuthController auth;

  /// Shown for a barber or the admin between the e-mail and the form (the desktop app puts the photo editor here).
  final Widget? photoSection;

  @override
  State<ProfileForm> createState() => _ProfileFormState();
}

class _ProfileFormState extends State<ProfileForm> {
  late final _first = TextEditingController(text: widget.auth.user!.firstName);
  late final _last = TextEditingController(text: widget.auth.user!.lastName);
  late final _phone = TextEditingController(
    text: widget.auth.user!.phone ?? '',
  );
  late final _address = TextEditingController(
    text: widget.auth.user!.address ?? '',
  );
  late int? _cityId = widget.auth.user!.cityId;
  // Not lazy on purpose: after a sign-out the user is gone, and dispose must not need it.
  final _bio = TextEditingController();
  String? _gender;
  final _form = GlobalKey<FormState>();
  bool _busy = false;

  @override
  void initState() {
    super.initState();
    _bio.text = widget.auth.user!.bio ?? '';
    _gender = widget.auth.user!.gender;
  }

  @override
  void dispose() {
    _first.dispose();
    _last.dispose();
    _phone.dispose();
    _address.dispose();
    _bio.dispose();
    super.dispose();
  }

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    final t = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    setState(() => _busy = true);
    try {
      await widget.auth.api.put<dynamic>(
        '/api/v1/me',
        body: {
          'firstName': _first.text.trim(),
          'lastName': _last.text.trim(),
          'phone': _phone.text.trim(),
          'address': _address.text.trim(),
          'cityId': _cityId,
        },
      );
      if (widget.auth.user!.isStaff) {
        await widget.auth.api.put<dynamic>(
          '/api/v1/me/employee-profile',
          body: {
            'gender': _gender,
            'bio': _bio.text.trim().isEmpty ? null : _bio.text.trim(),
          },
        );
      }
      await widget.auth.reloadUser();
      messenger.showSnackBar(SnackBar(content: Text(t.profileSaved)));
    } on AppException catch (e) {
      messenger.showSnackBar(SnackBar(content: Text(e.detail)));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    final user = widget.auth.user!;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        if (user.isStaff && widget.photoSection != null) ...[
          widget.photoSection!,
          const SizedBox(height: 20),
        ],
        Form(
          key: _form,
          child: Column(
            children: [
              TextFormField(
                key: const Key('profile_first'),
                controller: _first,
                maxLength: FieldLimits.personName,
                decoration: InputDecoration(labelText: t.firstName),
                validator: (v) => Validators.personName(t, v),
              ),
              const SizedBox(height: 16),
              TextFormField(
                key: const Key('profile_last'),
                controller: _last,
                maxLength: FieldLimits.personName,
                decoration: InputDecoration(labelText: t.lastName),
                validator: (v) => Validators.personName(t, v),
              ),
              const SizedBox(height: 16),
              if (user.isStaff) ...[
                DropdownButtonFormField<String>(
                  key: const Key('profile_gender'),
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
                  onChanged: (v) => setState(() => _gender = v),
                ),
                const SizedBox(height: 16),
              ],
              TextFormField(
                key: const Key('profile_phone'),
                controller: _phone,
                keyboardType: TextInputType.phone,
                inputFormatters: const [PhoneInputFormatter()],
                maxLength: FieldLimits.phone,
                decoration: InputDecoration(labelText: t.phone),
                validator: (v) => Validators.phone(t, v, required: true),
              ),
              const SizedBox(height: 16),
              AddressField(
                fieldKey: const Key('profile_address'),
                controller: _address,
              ),
              const SizedBox(height: 16),
              CityField(
                fieldKey: const Key('profile_city'),
                load: widget.auth.cities,
                value: _cityId,
                onChanged: (c) => _cityId = c.id,
              ),
              if (user.isStaff) ...[
                const SizedBox(height: 16),
                TextFormField(
                  key: const Key('profile_bio'),
                  controller: _bio,
                  maxLines: 3,
                  maxLength: FieldLimits.bio,
                  decoration: InputDecoration(
                    labelText: t.bio,
                    alignLabelWithHint: true,
                  ),
                  validator: (v) => Validators.text(t, v, max: FieldLimits.bio),
                ),
              ],
            ],
          ),
        ),
        const SizedBox(height: 24),
        FilledButton(
          key: const Key('profile_save'),
          style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(48)),
          onPressed: _busy ? null : _save,
          child: Text(t.saveChanges),
        ),
        const SizedBox(height: 28),
        FormSectionTitle(t.loginDetails),
        KeyedSubtree(
          // Rebuilt after a change, so the field shows the new address.
          key: ValueKey(user.email),
          child: TextFormField(
            key: const Key('profile_email'),
            initialValue: user.email,
            enabled: false,
            decoration: InputDecoration(
              labelText: t.email,
              suffixIcon: const Icon(Icons.lock_outline, size: 18),
            ),
          ),
        ),
        const SizedBox(height: 12),
        // Only a client changes their own address; a barber's is the admin's to change.
        if (!user.isStaff) ...[
          SizedBox(
            width: double.infinity,
            child: OutlinedButton.icon(
              key: const Key('change_email'),
              style: OutlinedButton.styleFrom(
                minimumSize: const Size.fromHeight(48),
              ),
              onPressed: () async {
                await showChangeEmailDialog(context, widget.auth);
                if (mounted) setState(() {});
              },
              icon: const Icon(Icons.alternate_email),
              label: Text(t.changeEmail),
            ),
          ),
          const SizedBox(height: 12),
        ],
        ChangePasswordButton(
          key: const Key('change_password'),
          onPressed: () => showChangePasswordDialog(context, widget.auth),
        ),
      ],
    );
  }
}

/// A client's own change of the sign-in address; asks for the current password.
Future<void> showChangeEmailDialog(BuildContext context, AuthController auth) =>
    showDialog<void>(
      context: context,
      builder: (_) => _ChangeEmailDialog(auth: auth),
    );

class _ChangeEmailDialog extends StatefulWidget {
  const _ChangeEmailDialog({required this.auth});

  final AuthController auth;

  @override
  State<_ChangeEmailDialog> createState() => _ChangeEmailDialogState();
}

class _ChangeEmailDialogState extends State<_ChangeEmailDialog> {
  final _form = GlobalKey<FormState>();
  final _email = TextEditingController();
  final _password = TextEditingController();
  final _code = TextEditingController();
  // Step one asks for the address and password; step two for the code that came to the new address.
  bool _codeSent = false;
  String _sentTo = '';
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _email.dispose();
    _password.dispose();
    _code.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (!_form.currentState!.validate()) return;
    final t = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      if (!_codeSent) {
        await widget.auth.api.post<dynamic>(
          '/api/v1/me/change-email',
          body: {
            'newEmail': _email.text.trim(),
            'currentPassword': _password.text,
          },
        );
        if (!mounted) return;
        setState(() {
          _codeSent = true;
          _sentTo = _email.text.trim();
        });
        return;
      }
      await widget.auth.api.post<dynamic>(
        '/api/v1/me/confirm-email',
        body: {'newEmail': _sentTo, 'code': _code.text.trim()},
      );
      await widget.auth.reloadUser();
      if (!mounted) return;
      Navigator.pop(context);
      messenger.showSnackBar(SnackBar(content: Text(t.emailChanged)));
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
      title: DialogHeader(t.changeEmail),
      content: SizedBox(
        width: 380,
        child: Form(
          key: _form,
          child: SingleChildScrollView(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                if (!_codeSent) ...[
                  TextFormField(
                    key: const Key('email_new'),
                    controller: _email,
                    keyboardType: TextInputType.emailAddress,
                    maxLength: FieldLimits.email,
                    decoration: InputDecoration(
                      labelText: t.newEmail,
                      counterText: '',
                    ),
                    validator: (v) => Validators.email(t, v),
                  ),
                  const SizedBox(height: 12),
                  TextFormField(
                    key: const Key('email_password'),
                    controller: _password,
                    obscureText: true,
                    decoration: InputDecoration(labelText: t.currentPassword),
                    validator: (v) =>
                        (v == null || v.isEmpty) ? t.requiredField : null,
                  ),
                ] else ...[
                  Text(t.emailCodeSent(_sentTo), key: const Key('email_sent')),
                  const SizedBox(height: 12),
                  TextFormField(
                    key: const Key('email_code'),
                    controller: _code,
                    keyboardType: TextInputType.number,
                    maxLength: 6,
                    inputFormatters: [FilteringTextInputFormatter.digitsOnly],
                    decoration: InputDecoration(
                      labelText: t.emailCode,
                      counterText: '',
                    ),
                    validator: (v) => (v == null || v.trim().isEmpty)
                        ? t.requiredField
                        : (v.trim().length == 6 ? null : t.emailCodeInvalid),
                  ),
                ],
                if (_error != null)
                  Padding(
                    padding: const EdgeInsets.only(top: 12),
                    child: Text(
                      _error!,
                      key: const Key('email_error'),
                      style: TextStyle(
                        color: Theme.of(context).colorScheme.error,
                      ),
                    ),
                  ),
              ],
            ),
          ),
        ),
      ),
      actions: dialogActions(
        context,
        cancelLabel: t.cancel,
        onCancel: _busy ? null : () => Navigator.pop(context),
        confirmKey: const Key('email_submit'),
        confirmLabel: _codeSent ? t.emailConfirm : t.save,
        onConfirm: _busy ? null : _submit,
      ),
    );
  }
}

/// Asks for the current and a new password. On success the account is signed out everywhere (the server ends
/// all sessions), so the person returns to the sign-in screen with a message.
Future<void> showChangePasswordDialog(
  BuildContext context,
  AuthController auth,
) => showDialog<void>(
  context: context,
  builder: (_) => _ChangePasswordDialog(auth: auth),
);

// A widget that owns its controllers, so they are disposed only after the dialog is really gone.
class _ChangePasswordDialog extends StatefulWidget {
  const _ChangePasswordDialog({required this.auth});

  final AuthController auth;

  @override
  State<_ChangePasswordDialog> createState() => _ChangePasswordDialogState();
}

class _ChangePasswordDialogState extends State<_ChangePasswordDialog> {
  final _form = GlobalKey<FormState>();
  final _current = TextEditingController();
  final _next = TextEditingController();
  final _repeat = TextEditingController();
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _current.dispose();
    _next.dispose();
    _repeat.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (!_form.currentState!.validate()) return;
    final t = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    final navigator = Navigator.of(context);
    final route = ModalRoute.of(context);
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await widget.auth.changePassword(_current.text, _next.text);
      // Changing the password signs the person out, and the sign-out already closed this dialog (AuthGate pops every
      // page above the first). Popping again would remove the sign-in screen itself and leave an empty, white app.
      if (route?.isActive ?? true) navigator.pop();
      messenger.showSnackBar(SnackBar(content: Text(t.passwordChanged)));
    } on AppException catch (e) {
      if (mounted) setState(() => _error = e.detail);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    String? required(String? v) =>
        (v == null || v.isEmpty) ? t.requiredField : null;
    return AlertDialog(
      title: DialogHeader(t.changePassword),
      content: SizedBox(
        width: 380,
        child: Form(
          key: _form,
          child: SingleChildScrollView(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                TextFormField(
                  key: const Key('pw_current'),
                  controller: _current,
                  obscureText: true,
                  decoration: InputDecoration(labelText: t.currentPassword),
                  validator: required,
                ),
                const SizedBox(height: 12),
                TextFormField(
                  key: const Key('pw_new'),
                  controller: _next,
                  obscureText: true,
                  decoration: InputDecoration(
                    labelText: t.newPassword,
                    helperText: t.passwordRules,
                    helperMaxLines: 2,
                  ),
                  validator: (v) => Validators.newPassword(t, v),
                ),
                const SizedBox(height: 12),
                TextFormField(
                  key: const Key('pw_repeat'),
                  controller: _repeat,
                  obscureText: true,
                  decoration: InputDecoration(labelText: t.repeatPassword),
                  validator: (v) {
                    if (v == null || v.isEmpty) return t.requiredField;
                    return v == _next.text ? null : t.passwordsDoNotMatch;
                  },
                ),
                if (_error != null)
                  Padding(
                    padding: const EdgeInsets.only(top: 12),
                    child: Text(
                      _error!,
                      key: const Key('pw_error'),
                      style: TextStyle(
                        color: Theme.of(context).colorScheme.error,
                      ),
                    ),
                  ),
              ],
            ),
          ),
        ),
      ),
      actions: dialogActions(
        context,
        cancelLabel: t.cancel,
        onCancel: _busy ? null : () => Navigator.pop(context),
        confirmKey: const Key('pw_submit'),
        confirmLabel: t.save,
        onConfirm: _busy ? null : _submit,
      ),
    );
  }
}
