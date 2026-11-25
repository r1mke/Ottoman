import 'package:flutter/material.dart';
import 'package:ottoman_core/ottoman_core.dart';

/// The client chooses how the goods reach them (pickup in the salon or delivery to an address) and how to pay:
/// by card now or on receipt (at the salon counter, or to the courier).
class CheckoutPage extends StatefulWidget {
  const CheckoutPage({
    super.key,
    required this.shop,
    required this.cart,
    required this.cardPayment,
  });

  final ShopApi shop;
  final CartController cart;
  final CardPaymentLauncher cardPayment;

  @override
  State<CheckoutPage> createState() => _CheckoutPageState();
}

class _CheckoutPageState extends State<CheckoutPage> {
  final _note = TextEditingController();
  final _deliveryForm = GlobalKey<FormState>();
  final _address = TextEditingController();
  final _city = TextEditingController();
  final _phone = TextEditingController();
  String _fulfilment = FulfilmentType.pickup;
  late String _payment = widget.cardPayment.isAvailable
      ? PaymentMethod.card
      : PaymentMethod.onReceipt;
  bool _busy = false;
  String? _error;

  bool get _cardAvailable => widget.cardPayment.isAvailable;

  /// One key for one intention to order: repeating the same tap (or a retry after a lost response) cannot create
  /// a second order. It changes when the choices that make a different order change.
  String _attempt = newIdempotencyKey();

  @override
  void dispose() {
    _note.dispose();
    _address.dispose();
    _city.dispose();
    _phone.dispose();
    super.dispose();
  }

  /// Sending an order cannot be taken back, so the customer confirms it first.
  Future<void> _confirmAndSubmit() async {
    final t = AppLocalizations.of(context);
    // The address is checked here for quick feedback; the server checks it again.
    if (_fulfilment == FulfilmentType.delivery &&
        !(_deliveryForm.currentState?.validate() ?? false)) {
      return;
    }
    final ok = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: Text(t.confirmOrderTitle),
        content: Text(
          t.confirmOrderBody(
            money(t, widget.cart.total),
            paymentMethodLabel(t, _payment, fulfilment: _fulfilment),
            _fulfilment == FulfilmentType.delivery
                ? t.deliveryTo('${_address.text.trim()}, ${_city.text.trim()}')
                : t.pickup,
          ),
          key: const Key('confirm_order_text'),
        ),
        actions: [
          TextButton(
            key: const Key('confirm_order_cancel'),
            onPressed: () => Navigator.pop(context, false),
            child: Text(t.cancel),
          ),
          FilledButton(
            key: const Key('confirm_order'),
            onPressed: () => Navigator.pop(context, true),
            child: Text(t.placeOrder),
          ),
        ],
      ),
    );
    if (ok == true && mounted) await _submit();
  }

  Future<void> _submit() async {
    final t = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    final navigator = Navigator.of(context);
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final order = await widget.shop.createOrder(
        quantities: widget.cart.toQuantities(),
        fulfilment: _fulfilment,
        delivery: _fulfilment == FulfilmentType.delivery
            ? DeliveryDetails(
                address: _address.text,
                city: _city.text,
                phone: _phone.text,
              )
            : null,
        paymentMethod: _payment,
        idempotencyKey: _attempt,
        note: _note.text.trim().isEmpty ? null : _note.text.trim(),
      );
      if (order.awaitsPayment) {
        // The card sheet needs a payment tied to an order, so the order exists while it is open. If the customer
        // closed it nothing was paid: withdraw the order (stock goes back) and keep the basket as it was.
        var result = await widget.cardPayment.pay(order);
        if (result == CardPaymentResult.failed) {
          // Not a plain cancel: the card may have been charged. Only the server knows; never withdraw such an
          // order here. Unpaid, it waits in "My orders" and closes on its own when it expires.
          if (await widget.shop.verifyPaid(order.id)) {
            result = CardPaymentResult.paid;
          } else {
            messenger.showSnackBar(
              SnackBar(
                key: const Key('payment_not_confirmed'),
                content: Text(t.paymentNotConfirmed),
              ),
            );
            return;
          }
        }
        if (result == CardPaymentResult.paid) {
          // The sheet says it went through; the server checks with the processor and finalises the order. If it
          // cannot confirm yet (still processing), the webhook does, so the customer is not held up here.
          await widget.shop.verifyPaid(order.id);
        }
        if (result != CardPaymentResult.paid) {
          await _withdraw(order);
          messenger.showSnackBar(
            SnackBar(
              content: Text(
                result == CardPaymentResult.unavailable
                    ? t.cardUnavailable
                    : t.paymentNotCompleted,
              ),
            ),
          );
          return;
        }
      }
      widget.cart.clear();
      messenger.showSnackBar(SnackBar(content: Text(t.orderPlaced)));
      navigator.popUntil((r) => r.isFirst);
    } on AppException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  /// Cancels an order whose payment never happened. A new attempt gets a new key, otherwise the server would
  /// hand back the cancelled order. If the cancel itself fails, the unpaid order simply expires on its own.
  Future<void> _withdraw(ShopOrder order) async {
    _attempt = newIdempotencyKey();
    try {
      await widget.shop.cancelOrder(order.id);
    } on AppException {
      // Left to the server's expiry of unpaid orders.
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    // While the order (and its payment) is in flight, leaving would lose track of it: back is blocked.
    return PopScope(
      canPop: !_busy,
      child: Scaffold(
        appBar: AppBar(
          title: Text(t.checkout),
          automaticallyImplyLeading: !_busy,
        ),
        body: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            Text(t.fulfilmentChoice, style: _heading(context)),
            RadioGroup<String>(
              groupValue: _fulfilment,
              onChanged: (v) => setState(() {
                _fulfilment = v!;
                _attempt = newIdempotencyKey();
              }),
              child: Column(
                children: [
                  RadioListTile<String>(
                    key: const Key('fulfil_pickup'),
                    value: FulfilmentType.pickup,
                    secondary: const Icon(Icons.storefront_outlined),
                    title: Text(t.pickup),
                  ),
                  RadioListTile<String>(
                    key: const Key('fulfil_delivery'),
                    value: FulfilmentType.delivery,
                    secondary: const Icon(Icons.local_shipping_outlined),
                    title: Text(t.delivery),
                  ),
                ],
              ),
            ),
            if (_fulfilment == FulfilmentType.delivery)
              Form(
                key: _deliveryForm,
                child: Column(
                  children: [
                    TextFormField(
                      key: const Key('delivery_address'),
                      controller: _address,
                      maxLength: 200,
                      textInputAction: TextInputAction.next,
                      decoration: InputDecoration(
                        labelText: t.deliveryAddress,
                      ),
                      onChanged: (_) => _attempt = newIdempotencyKey(),
                      validator: (v) => (v ?? '').trim().length < 5
                          ? t.deliveryAddressRequired
                          : null,
                    ),
                    TextFormField(
                      key: const Key('delivery_city'),
                      controller: _city,
                      maxLength: 80,
                      textInputAction: TextInputAction.next,
                      decoration: InputDecoration(labelText: t.deliveryCity),
                      onChanged: (_) => _attempt = newIdempotencyKey(),
                      validator: (v) => (v ?? '').trim().length < 2
                          ? t.deliveryCityRequired
                          : null,
                    ),
                    TextFormField(
                      key: const Key('delivery_phone'),
                      controller: _phone,
                      keyboardType: TextInputType.phone,
                      decoration: InputDecoration(labelText: t.deliveryPhone),
                      onChanged: (_) => _attempt = newIdempotencyKey(),
                      validator: (v) => (v ?? '').trim().isEmpty
                          ? t.deliveryPhoneRequired
                          : Validators.phone(t, v),
                    ),
                  ],
                ),
              ),
            const Divider(),
            Text(t.payment, style: _heading(context)),
            RadioGroup<String>(
              groupValue: _payment,
              onChanged: (v) => setState(() {
                _payment = v!;
                _attempt = newIdempotencyKey();
              }),
              child: Column(
                children: [
                  RadioListTile<String>(
                    key: const Key('pay_card'),
                    value: PaymentMethod.card,
                    enabled: _cardAvailable,
                    title: Text(t.payByCard),
                    subtitle: _cardAvailable ? null : Text(t.cardUnavailable),
                  ),
                  RadioListTile<String>(
                    key: const Key('pay_receipt'),
                    value: PaymentMethod.onReceipt,
                    title: Text(
                      paymentMethodLabel(
                        t,
                        PaymentMethod.onReceipt,
                        fulfilment: _fulfilment,
                      ),
                    ),
                  ),
                ],
              ),
            ),
            const SizedBox(height: 8),
            TextFormField(
              controller: _note,
              maxLines: 2,
              maxLength: 500,
              decoration: InputDecoration(labelText: t.note),
            ),
            const SizedBox(height: 8),
            Row(
              children: [
                Text(t.total, style: Theme.of(context).textTheme.titleMedium),
                const Spacer(),
                Text(
                  money(t, widget.cart.total),
                  style: Theme.of(context).textTheme.titleLarge
                      ?.copyWith(fontWeight: FontWeight.w800),
                ),
              ],
            ),
            if (_error != null)
              Padding(
                padding: const EdgeInsets.only(top: 12),
                child: Text(
                  _error!,
                  key: const Key('checkout_error'),
                  style: TextStyle(color: Theme.of(context).colorScheme.error),
                ),
              ),
            const SizedBox(height: 16),
            FilledButton(
              key: const Key('place_order'),
              style: FilledButton.styleFrom(
                minimumSize: const Size.fromHeight(52),
              ),
              onPressed: _busy ? null : _confirmAndSubmit,
              child: _busy
                  ? const SizedBox(
                      width: 22,
                      height: 22,
                      child: CircularProgressIndicator(strokeWidth: 2),
                    )
                  : Text(t.placeOrder),
            ),
          ],
        ),
      ),
    );
  }

  TextStyle? _heading(BuildContext context) =>
      Theme.of(context).textTheme.titleMedium
          ?.copyWith(fontWeight: FontWeight.w700);
}
