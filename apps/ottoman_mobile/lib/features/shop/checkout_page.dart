import 'package:flutter/material.dart';
import 'package:ottoman_core/ottoman_core.dart';

import 'my_orders_page.dart';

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
  ReferenceEntry? _city;

  /// The client's profile, read when delivery is first chosen; [_useProfile] sends its address.
  AppUser? _profile;
  bool _profileAsked = false;
  bool _useProfile = false;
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
    _phone.dispose();
    super.dispose();
  }

  /// Whether the profile has everything a delivery needs.
  static bool _complete(AppUser u) =>
      (u.address?.isNotEmpty ?? false) &&
      (u.phone?.isNotEmpty ?? false) &&
      u.cityId != null;

  Future<void> _loadProfile() async {
    if (_profileAsked) return;
    _profileAsked = true;
    try {
      final me = await widget.shop.me();
      if (!mounted || !_complete(me)) return;
      setState(() {
        _profile = me;
        // Somebody who has already started typing is not switched away from it.
        _useProfile = _address.text.isEmpty && _phone.text.isEmpty;
      });
    } on AppException {
      // The fields are there to be filled in by hand.
    }
  }

  DeliveryDetails _delivery() => _useProfile
      ? DeliveryDetails(
          address: _profile!.address!,
          cityId: _profile!.cityId!,
          phone: _profile!.phone!,
        )
      : DeliveryDetails(
          address: _address.text,
          cityId: _city!.id,
          phone: _phone.text,
        );

  String _deliveryProfileLine() =>
      '${_profile!.address}, ${_profile!.cityName}';

  String _deliveryLine() => _useProfile
      ? _deliveryProfileLine()
      : '${_address.text.trim()}, ${_city!.name}';

  /// Sending an order cannot be taken back, so the customer confirms it first.
  Future<void> _confirmAndSubmit() async {
    final t = AppLocalizations.of(context);
    // The address is checked here for quick feedback; the server checks it again.
    if (_fulfilment == FulfilmentType.delivery &&
        !_useProfile &&
        (!(_deliveryForm.currentState?.validate() ?? false) || _city == null)) {
      return;
    }
    // The counter counts what the eye sees; the server counts UTF-16 units (an emoji is two).
    if (Validators.text(t, _note.text, max: FieldLimits.note) != null) return;
    final ok = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: Text(t.confirmOrderTitle),
        content: Text(
          t.confirmOrderBody(
            money(t, widget.cart.total),
            paymentMethodLabel(t, _payment, fulfilment: _fulfilment),
            _fulfilment == FulfilmentType.delivery
                ? t.deliveryTo(_deliveryLine())
                : t.pickup,
          ),
          key: const Key('confirm_order_text'),
        ),
        actions: dialogActions(
          context,
          cancelKey: const Key('confirm_order_cancel'),
          cancelLabel: t.cancel,
          onCancel: () => Navigator.pop(context, false),
          confirmKey: const Key('confirm_order'),
          confirmLabel: t.placeOrder,
          onConfirm: () => Navigator.pop(context, true),
        ),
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
        delivery: _fulfilment == FulfilmentType.delivery ? _delivery() : null,
        paymentMethod: _payment,
        idempotencyKey: _attempt,
        note: _note.text.trim().isEmpty ? null : _note.text.trim(),
      );
      if (order.awaitsPayment) {
        // The card sheet needs a payment tied to an order, so the order exists while it is open.
        final sheet = await widget.cardPayment.pay(order);
        if (sheet == CardPaymentResult.cancelled ||
            sheet == CardPaymentResult.unavailable) {
          // Nothing was charged: withdraw the order (stock goes back) and keep the basket as it was.
          await _withdraw(order);
          messenger.showSnackBar(
            SnackBar(
              content: Text(
                sheet == CardPaymentResult.unavailable
                    ? t.cardUnavailable
                    : t.paymentNotCompleted,
              ),
            ),
          );
          return;
        }
        // Paid, or an unclear error: the card may have been charged, so only the server decides (it asks the
        // processor itself). Success is shown only when it confirms; such an order is never withdrawn here.
        final outcome = paymentOutcome(
          sheet,
          serverConfirmed: await widget.shop.verifyPaid(order.id),
        );
        if (outcome == PaymentOutcome.awaitingConfirmation) {
          AwaitingPayments.ids.add(order.id);
          // The sheet said it went through: the order exists, so the basket is done with. After an unclear error
          // the basket stays; the order waits in "My orders" either way.
          if (sheet == CardPaymentResult.paid) widget.cart.clear();
          messenger.showSnackBar(
            SnackBar(
              key: const Key('payment_not_confirmed'),
              duration: const Duration(seconds: 8),
              content: Text(t.paymentAwaitingConfirmation),
              action: SnackBarAction(
                label: t.myOrders,
                onPressed: () => navigator.push(
                  MaterialPageRoute<void>(
                    builder: (_) => MyOrdersPage(
                      shop: widget.shop,
                      cardPayment: widget.cardPayment,
                    ),
                  ),
                ),
              ),
            ),
          );
          if (sheet == CardPaymentResult.paid) {
            navigator.popUntil((r) => r.isFirst);
          }
          return;
        }
        widget.cart.clear();
        messenger.showSnackBar(
          SnackBar(
            key: const Key('payment_confirmed'),
            content: Text(t.paymentConfirmedOrderPlaced),
          ),
        );
        navigator.popUntil((r) => r.isFirst);
        return;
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
                if (v == FulfilmentType.delivery) _loadProfile();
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
            if (_fulfilment == FulfilmentType.delivery && _profile != null)
              RadioGroup<bool>(
                groupValue: _useProfile,
                onChanged: (v) => setState(() {
                  _useProfile = v!;
                  _attempt = newIdempotencyKey();
                }),
                child: Column(
                  children: [
                    RadioListTile<bool>(
                      key: const Key('delivery_use_profile'),
                      value: true,
                      title: Text(t.deliveryUseProfile),
                      subtitle: Text(
                        '${_deliveryProfileLine()}\n${_profile!.phone}',
                      ),
                    ),
                    RadioListTile<bool>(
                      key: const Key('delivery_use_other'),
                      value: false,
                      title: Text(t.deliveryUseOther),
                    ),
                  ],
                ),
              ),
            if (_fulfilment == FulfilmentType.delivery && !_useProfile)
              Form(
                key: _deliveryForm,
                child: Column(
                  children: [
                    AddressField(
                      fieldKey: const Key('delivery_address'),
                      controller: _address,
                      label: t.deliveryAddress,
                      onChanged: (_) => _attempt = newIdempotencyKey(),
                    ),
                    CityField(
                      fieldKey: const Key('delivery_city'),
                      load: widget.shop.cities.all,
                      value: _city?.id,
                      label: t.deliveryCity,
                      onChanged: (c) => setState(() {
                        _city = c;
                        _attempt = newIdempotencyKey();
                      }),
                    ),
                    TextFormField(
                      key: const Key('delivery_phone'),
                      controller: _phone,
                      keyboardType: TextInputType.phone,
                      inputFormatters: const [PhoneInputFormatter()],
                      maxLength: FieldLimits.phone,
                      decoration: InputDecoration(
                        labelText: t.deliveryPhone,
                        counterText: '',
                      ),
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
              maxLength: FieldLimits.note,
              autovalidateMode: AutovalidateMode.onUserInteraction,
              validator: (v) => Validators.text(t, v, max: FieldLimits.note),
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
