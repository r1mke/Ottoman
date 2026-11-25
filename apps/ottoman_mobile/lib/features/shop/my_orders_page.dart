import 'package:flutter/material.dart';
import 'package:ottoman_core/ottoman_core.dart';

class MyOrdersPage extends StatefulWidget {
  const MyOrdersPage({
    super.key,
    required this.shop,
    required this.cardPayment,
  });

  final ShopApi shop;
  final CardPaymentLauncher cardPayment;

  @override
  State<MyOrdersPage> createState() => _MyOrdersPageState();
}

class _MyOrdersPageState extends State<MyOrdersPage> {
  int _version = 0;

  /// The status to show (null = all). Sent to the server, so every page of the list matches it.
  String? _status;

  static const _statuses = [
    OrderStatus.pendingPayment,
    OrderStatus.placed,
    OrderStatus.fulfilled,
    OrderStatus.cancelled,
    OrderStatus.expired,
  ];

  Future<void> _cancel(ShopOrder o) async {
    final t = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: DialogHeader(t.cancelOrder),
        content: Text(t.cancelOrderQuestion),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(ctx, false),
            child: Text(t.no),
          ),
          FilledButton(
            key: const Key('confirm_cancel_order'),
            style: FilledButton.styleFrom(minimumSize: const Size(96, 44)),
            onPressed: () => Navigator.pop(ctx, true),
            child: Text(t.yes),
          ),
        ],
      ),
    );
    if (ok != true) return;
    try {
      await widget.shop.cancelOrder(o.id);
    } on AppException catch (e) {
      messenger.showSnackBar(SnackBar(content: Text(e.message)));
    }
    if (mounted) setState(() => _version++);
  }

  /// The order whose payment sheet is open; while set, no second sheet can be opened (double tap).
  int? _paying;

  Future<void> _pay(ShopOrder o) async {
    if (_paying != null) return;
    final t = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    void say(String text) => messenger
      ..hideCurrentSnackBar()
      ..showSnackBar(
        SnackBar(key: const Key('pay_result'), content: Text(text)),
      );
    setState(() => _paying = o.id);
    try {
      // The list does not carry payment secrets; fetch the one order (it may have been paid or closed meanwhile).
      final fresh = await widget.shop.order(o.id);
      if (!fresh.awaitsPayment) return;
      final result = await widget.cardPayment.pay(fresh);
      // Success or an unclear error: the server verifies with the processor (the app never records a payment),
      // and only its confirmation counts as a successful payment.
      final confirmed =
          (result == CardPaymentResult.paid ||
              result == CardPaymentResult.failed) &&
          await widget.shop.verifyPaid(o.id);
      final outcome = paymentOutcome(result, serverConfirmed: confirmed);
      if (outcome == PaymentOutcome.awaitingConfirmation) {
        AwaitingPayments.ids.add(o.id);
      }
      say(switch (outcome) {
        PaymentOutcome.confirmed => t.paymentSucceeded,
        PaymentOutcome.awaitingConfirmation => t.paymentAwaitingConfirmation,
        PaymentOutcome.cancelled => t.paymentCancelledPayLater,
        PaymentOutcome.unavailable => t.cardUnavailable,
      });
    } on AppException catch (e) {
      say(e.message);
    } finally {
      if (mounted) {
        setState(() {
          _paying = null;
          _version++;
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    return Scaffold(
      appBar: AppBar(title: Text(t.myOrders)),
      body: Column(
        children: [
          // The status filter: choosing one loads its first page from the server.
          SizedBox(
            height: 56,
            child: ListView(
              key: const Key('order_status_chips'),
              scrollDirection: Axis.horizontal,
              padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
              children: [
                for (final s in <String?>[null, ..._statuses])
                  Padding(
                    padding: const EdgeInsets.only(right: 8),
                    child: ChoiceChip(
                      key: Key('order_status_${s ?? 'all'}'),
                      label: Text(
                        s == null ? t.allStatuses : orderStatusLabel(t, s),
                      ),
                      selected: _status == s,
                      onSelected: (_) => setState(() => _status = s),
                    ),
                  ),
              ],
            ),
          ),
          Expanded(child: _list(t)),
        ],
      ),
    );
  }

  /// All matching orders, a page at a time ("Load more").
  Widget _list(AppLocalizations t) => LoadMoreList<ShopOrder>(
    key: ValueKey('$_version-$_status'),
    load: (page, size) =>
        widget.shop.orders(status: _status, page: page, pageSize: size),
    skeleton: const ListSkeleton(rowHeight: 110),
    emptyMessage: t.noOrders,
    itemBuilder: (context, o, _) {
      // The server's word wins: once it reports the order paid or closed, the hint is dropped.
      if (!o.awaitsPayment) AwaitingPayments.ids.remove(o.id);
      final awaiting = AwaitingPayments.ids.contains(o.id);
      return OrderCard(
        order: o,
        awaitingConfirmation: awaiting,
        onCancel: o.clientCanCancel ? () => _cancel(o) : null,
        onPay: o.awaitsPayment && !awaiting && _paying == null
            ? () => _pay(o)
            : null,
      );
    },
  );
}

class OrderCard extends StatelessWidget {
  const OrderCard({
    super.key,
    required this.order,
    this.onCancel,
    this.onPay,
    this.awaitingConfirmation = false,
  });

  final ShopOrder order;

  /// The card sheet finished but the server has not confirmed the payment yet.
  final bool awaitingConfirmation;
  final VoidCallback? onCancel;
  final VoidCallback? onPay;

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    final scheme = Theme.of(context).colorScheme;
    final o = order;
    final local = o.createdAtUtc.toLocal();
    return Card(
      key: Key('order_${o.id}'),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Expanded(
                  child: Text(
                    t.orderFrom(formatDay(o.createdAtUtc)),
                    style: const TextStyle(fontWeight: FontWeight.w800),
                  ),
                ),
                if (o.isPaid)
                  Padding(
                    padding: const EdgeInsets.only(right: 6),
                    child: Chip(
                      key: Key('paid_${o.id}'),
                      label: Text(t.paymentStatusSucceeded),
                      visualDensity: VisualDensity.compact,
                    ),
                  ),
                Chip(
                  label: Text(
                    orderStatusLabel(t, o.status),
                    style: TextStyle(
                      color: orderStatusColor(scheme, o.status),
                      fontWeight: FontWeight.w700,
                    ),
                  ),
                ),
              ],
            ),
            Text(o.itemSummary),
            // The sheet finished but the server has not confirmed the payment yet.
            if (awaitingConfirmation)
              Padding(
                padding: const EdgeInsets.only(top: 4),
                child: Row(
                  key: Key('awaiting_${o.id}'),
                  children: [
                    Icon(Icons.hourglass_top, size: 16, color: scheme.tertiary),
                    const SizedBox(width: 4),
                    Expanded(
                      child: Text(
                        t.paymentAwaitingShort,
                        style: TextStyle(
                          color: scheme.tertiary,
                          fontWeight: FontWeight.w700,
                        ),
                      ),
                    ),
                  ],
                ),
              ),
            if (o.cancelReason != null && o.cancelReason!.isNotEmpty)
              Padding(
                padding: const EdgeInsets.only(top: 4),
                child: Text(
                  t.orderCancelReason(o.cancelReason!),
                  key: Key('cancel_reason_${o.id}'),
                  style: TextStyle(color: scheme.error),
                ),
              ),
            const SizedBox(height: 4),
            Text(
              '${paymentMethodLabel(t, o.paymentMethod, fulfilment: o.fulfilment)} · ${fulfilmentLabel(t, o.fulfilment)}',
              style: TextStyle(color: scheme.outline, fontSize: 12),
            ),
            if (o.deliveryLine != null)
              Text(
                o.deliveryLine!,
                key: Key('delivery_${o.id}'),
                style: TextStyle(color: scheme.outline, fontSize: 12),
              ),
            Text(
              '${local.day}.${local.month}.${local.year}.',
              style: TextStyle(color: scheme.outline, fontSize: 12),
            ),
            const SizedBox(height: 8),
            Row(
              children: [
                Text(
                  money(t, o.totalPrice),
                  style: const TextStyle(
                    fontWeight: FontWeight.w800,
                    fontSize: 16,
                  ),
                ),
                Expanded(
                  child: Wrap(
                    alignment: WrapAlignment.end,
                    crossAxisAlignment: WrapCrossAlignment.center,
                    spacing: 8,
                    children: [
                      if (onPay != null)
                        FilledButton(
                          key: Key('pay_${o.id}'),
                          onPressed: onPay,
                          child: Text(t.payNow),
                        ),
                      if (onCancel != null)
                        TextButton(
                          key: Key('cancel_order_${o.id}'),
                          onPressed: onCancel,
                          child: Text(t.cancelOrder),
                        ),
                    ],
                  ),
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}
