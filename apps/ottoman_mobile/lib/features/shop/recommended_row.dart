import 'package:flutter/material.dart';
import 'package:ottoman_core/ottoman_core.dart';

import 'shop_sections.dart';

/// "Možda vam se sviđa" / "Slično": a row that looks like every other section of the shop, with the reason for
/// each suggestion under the product. Hidden while loading, on error and when there is nothing to suggest:
/// a suggestion row must never get in the way.
class RecommendedRow extends StatelessWidget {
  const RecommendedRow({
    super.key,
    required this.title,
    this.eyebrow,
    this.centered = false,
    this.top = 28,
    this.inset,
    required this.load,
    required this.cart,
    required this.onOpen,
  });

  final String title;
  final String? eyebrow;
  final bool centered;
  final double top;

  /// Side margin of the heading and the tiles; null keeps the shop's, 0 inside an already padded page.
  final double? inset;
  final Future<List<Recommended<Product>>> Function() load;
  final CartController cart;
  final void Function(Product) onOpen;

  @override
  Widget build(BuildContext context) {
    return FutureBuilder<List<Recommended<Product>>>(
      future: load(),
      builder: (context, snap) {
        final items = snap.data;
        if (items == null || items.isEmpty) return const SizedBox.shrink();
        return Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            SectionHeading(
              title,
              eyebrow: eyebrow,
              centered: centered,
              top: 28,
              side: inset ?? 20,
            ),
            SizedBox(
              height: 280,
              child: ListView.separated(
                scrollDirection: Axis.horizontal,
                padding: EdgeInsets.symmetric(horizontal: inset ?? 16),
                itemCount: items.length,
                separatorBuilder: (_, _) => const SizedBox(width: 12),
                itemBuilder: (context, i) => ProductTile(
                  product: items[i].item,
                  cart: cart,
                  onOpen: onOpen,
                  keyPrefix: 'reco',
                  reason: items[i].reason,
                ),
              ),
            ),
          ],
        );
      },
    );
  }
}
