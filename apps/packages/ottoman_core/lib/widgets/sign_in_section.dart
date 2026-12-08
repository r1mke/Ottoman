import 'package:flutter/material.dart';

import '../l10n/app_localizations.dart';

/// The heading of a group of fields inside a form.
class FormSectionTitle extends StatelessWidget {
  const FormSectionTitle(this.text, {super.key});

  final String text;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.only(bottom: 12),
    child: Row(
      children: [
        Text(
          text,
          style: Theme.of(context).textTheme.titleSmall
              ?.copyWith(fontWeight: FontWeight.w700),
        ),
        const SizedBox(width: 12),
        const Expanded(child: Divider()),
      ],
    ),
  );
}

/// The one button that opens a password change, wherever it appears (own profile, barber, client).
class ChangePasswordButton extends StatelessWidget {
  const ChangePasswordButton({super.key, required this.onPressed});

  final VoidCallback? onPressed;

  @override
  Widget build(BuildContext context) => SizedBox(
    width: double.infinity,
    child: OutlinedButton.icon(
      style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(48)),
      onPressed: onPressed,
      icon: const Icon(Icons.lock_outline),
      label: Text(AppLocalizations.of(context).changePassword),
    ),
  );
}
