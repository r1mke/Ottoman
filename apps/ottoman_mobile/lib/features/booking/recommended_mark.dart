import 'package:flutter/material.dart';
import 'package:ottoman_core/ottoman_core.dart';

/// A small "recommended" mark with the server's reason, shown on the card of a suggested barber or service.
class RecommendedMark extends StatelessWidget {
  const RecommendedMark({
    super.key,
    required this.reason,
    this.centered = false,
  });

  final String reason;
  final bool centered;

  @override
  Widget build(BuildContext context) {
    final color = Theme.of(context).colorScheme.primary;
    return Padding(
      padding: const EdgeInsets.only(top: 6),
      child: Column(
        crossAxisAlignment: centered
            ? CrossAxisAlignment.center
            : CrossAxisAlignment.start,
        children: [
          Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              Icon(Icons.auto_awesome, size: 14, color: color),
              const SizedBox(width: 4),
              Flexible(
                child: Text(
                  AppLocalizations.of(context).recommendedLabel,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: TextStyle(
                    color: color,
                    fontSize: 12,
                    fontWeight: FontWeight.w700,
                  ),
                ),
              ),
            ],
          ),
          Text(
            reason,
            maxLines: 3,
            overflow: TextOverflow.ellipsis,
            textAlign: centered ? TextAlign.center : TextAlign.start,
            style: const TextStyle(fontSize: 11, fontStyle: FontStyle.italic),
          ),
        ],
      ),
    );
  }
}
