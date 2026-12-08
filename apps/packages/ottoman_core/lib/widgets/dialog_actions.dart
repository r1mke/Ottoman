import 'package:flutter/material.dart';

/// The buttons under a confirmation popup. On a phone they share one line, half each: the way out outlined on the
/// left, the action filled in the main colour on the right. On a wide screen they stay compact at the right end.
/// Use as `AlertDialog(actions: dialogActions(context, ...))`.
List<Widget> dialogActions(
  BuildContext context, {
  required String cancelLabel,
  required VoidCallback? onCancel,
  Key? cancelKey,
  required String confirmLabel,
  required VoidCallback? onConfirm,
  Key? confirmKey,

  /// A third, less important choice: under the two buttons on a phone, between them on a wide screen.
  Widget? extra,
}) {
  if (MediaQuery.sizeOf(context).width >= 600) {
    return [
      TextButton(key: cancelKey, onPressed: onCancel, child: Text(cancelLabel)),
      ?extra,
      FilledButton(
        key: confirmKey,
        style: FilledButton.styleFrom(minimumSize: const Size(120, 44)),
        onPressed: onConfirm,
        child: Text(confirmLabel),
      ),
    ];
  }
  const size = Size(0, 48);
  const padding = EdgeInsets.symmetric(horizontal: 8);
  Widget label(String text) =>
      Text(text, textAlign: TextAlign.center, maxLines: 2);
  return [
    Row(
      children: [
        Expanded(
          child: OutlinedButton(
            key: cancelKey,
            style: OutlinedButton.styleFrom(
              minimumSize: size,
              padding: padding,
            ),
            onPressed: onCancel,
            child: label(cancelLabel),
          ),
        ),
        const SizedBox(width: 12),
        Expanded(
          child: FilledButton(
            key: confirmKey,
            style: FilledButton.styleFrom(minimumSize: size, padding: padding),
            onPressed: onConfirm,
            child: label(confirmLabel),
          ),
        ),
      ],
    ),
    if (extra != null) Center(child: extra),
  ];
}
