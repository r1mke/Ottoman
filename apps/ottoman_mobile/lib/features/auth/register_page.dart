import 'package:flutter/material.dart';
import 'package:ottoman_core/ottoman_core.dart';

class RegisterPage extends StatefulWidget {
  const RegisterPage({super.key, required this.auth});

  final AuthController auth;

  @override
  State<RegisterPage> createState() => _RegisterPageState();
}

class _RegisterPageState extends State<RegisterPage> {
  final _form = GlobalKey<FormState>();
  final _first = TextEditingController();
  final _last = TextEditingController();
  final _email = TextEditingController();
  final _phone = TextEditingController();
  final _password = TextEditingController();
  final _address = TextEditingController();
  int? _cityId;
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    for (final c in [_first, _last, _email, _phone, _address, _password]) {
      c.dispose();
    }
    super.dispose();
  }

  Future<void> _submit() async {
    if (!_form.currentState!.validate() || _cityId == null) return;
    final t = AppLocalizations.of(context);
    final navigator = Navigator.of(context);
    final messenger = ScaffoldMessenger.of(context);
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await widget.auth.register(
        firstName: _first.text.trim(),
        lastName: _last.text.trim(),
        email: _email.text.trim(),
        phone: _phone.text.trim(),
        address: _address.text.trim(),
        cityId: _cityId!,
        password: _password.text,
      );
      messenger.showSnackBar(SnackBar(content: Text(t.registrationDone)));
      navigator.pop();
    } on AppException catch (e) {
      // Server validation errors (e.g. password policy) arrive per field.
      if (mounted) setState(() => _error = e.detail);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    return Scaffold(
      appBar: AppBar(title: Text(t.register)),
      body: SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(24),
          child: Form(
            key: _form,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                TextFormField(
                  key: const Key('reg_first'),
                  controller: _first,
                  maxLength: FieldLimits.personName,
                  textInputAction: TextInputAction.next,
                  decoration: InputDecoration(labelText: t.firstName),
                  validator: (v) => Validators.personName(t, v),
                ),
                const SizedBox(height: 16),
                TextFormField(
                  key: const Key('reg_last'),
                  controller: _last,
                  maxLength: FieldLimits.personName,
                  textInputAction: TextInputAction.next,
                  decoration: InputDecoration(labelText: t.lastName),
                  validator: (v) => Validators.personName(t, v),
                ),
                const SizedBox(height: 16),
                TextFormField(
                  key: const Key('reg_email'),
                  controller: _email,
                  keyboardType: TextInputType.emailAddress,
                  maxLength: FieldLimits.email,
                  textInputAction: TextInputAction.next,
                  decoration: InputDecoration(
                    labelText: t.email,
                    helperText: t.emailIsYourLogin,
                    counterText: '',
                  ),
                  validator: (v) => Validators.email(t, v),
                ),
                const SizedBox(height: 16),
                TextFormField(
                  key: const Key('reg_phone'),
                  controller: _phone,
                  keyboardType: TextInputType.phone,
                  inputFormatters: const [PhoneInputFormatter()],
                  maxLength: FieldLimits.phone,
                  textInputAction: TextInputAction.next,
                  decoration: InputDecoration(
                    labelText: t.phone,
                    counterText: '',
                  ),
                  validator: (v) => Validators.phone(t, v, required: true),
                ),
                const SizedBox(height: 16),
                AddressField(
                  fieldKey: const Key('reg_address'),
                  controller: _address,
                ),
                const SizedBox(height: 16),
                CityField(
                  fieldKey: const Key('reg_city'),
                  load: widget.auth.registrationCities,
                  value: _cityId,
                  onChanged: (c) => _cityId = c.id,
                ),
                const SizedBox(height: 16),
                TextFormField(
                  key: const Key('reg_password'),
                  controller: _password,
                  obscureText: true,
                  decoration: InputDecoration(
                    labelText: t.password,
                    helperText: t.passwordRules,
                    helperMaxLines: 2,
                  ),
                  validator: (v) => Validators.newPassword(t, v),
                ),
                if (_error != null) ...[
                  const SizedBox(height: 12),
                  Text(
                    _error!,
                    style: TextStyle(
                      color: Theme.of(context).colorScheme.error,
                    ),
                  ),
                ],
                const SizedBox(height: 24),
                FilledButton(
                  key: const Key('reg_submit'),
                  onPressed: _busy ? null : _submit,
                  child: _busy
                      ? const SizedBox(
                          width: 20,
                          height: 20,
                          child: CircularProgressIndicator(strokeWidth: 2),
                        )
                      : Text(t.createAccount),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
