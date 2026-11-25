import 'shop_models.dart';

enum CardPaymentResult {
  paid,

  /// The customer closed the sheet: nothing was charged.
  cancelled,

  /// The sheet could not be opened (no keys, no payment on the order): nothing was charged.
  unavailable,

  /// The sheet ended with an error that is not a plain cancel (declined, timeout, unknown). The card may or may
  /// not have been charged: ask the server before touching the order.
  failed,
}

/// What the customer is told after a card payment attempt.
enum PaymentOutcome {
  /// The server verified the payment with the processor: only now is it a success.
  confirmed,

  /// The sheet finished (or failed unclearly) but the server cannot confirm the payment yet: the order waits in
  /// "My orders" and its payment shows as pending until the processor's confirmation arrives.
  awaitingConfirmation,

  /// The customer closed the sheet: nothing was charged.
  cancelled,

  /// Card payment could not start.
  unavailable,
}

/// Pure rule: success is shown only when the server confirmed it, never because the sheet says so.
PaymentOutcome paymentOutcome(
  CardPaymentResult sheet, {
  required bool serverConfirmed,
}) {
  if (serverConfirmed) return PaymentOutcome.confirmed;
  return switch (sheet) {
    CardPaymentResult.paid ||
    CardPaymentResult.failed => PaymentOutcome.awaitingConfirmation,
    CardPaymentResult.cancelled => PaymentOutcome.cancelled,
    CardPaymentResult.unavailable => PaymentOutcome.unavailable,
  };
}

/// Orders whose card sheet finished in this session but whose payment the server has not confirmed yet. Only a hint
/// for the order list ("payment awaiting confirmation" instead of a second "Pay" button); the server stays the
/// source of truth and the id is dropped as soon as it reports the order paid or closed.
abstract final class AwaitingPayments {
  static final ids = <int>{};
}

/// Seam for the card payment sheet, so the shop screens stay testable without a native SDK.
/// The default implementation reports that card payment is not available.
abstract class CardPaymentLauncher {
  const CardPaymentLauncher();

  bool get isAvailable;

  /// Called once after sign-in so the launcher can fetch its configuration.
  Future<void> prepare() async {}

  /// [order] must carry a `paymentClientSecret` (only the owner's unpaid card order does).
  Future<CardPaymentResult> pay(ShopOrder order);
}

class UnavailableCardPayment extends CardPaymentLauncher {
  const UnavailableCardPayment();

  @override
  bool get isAvailable => false;

  @override
  Future<CardPaymentResult> pay(ShopOrder order) async =>
      CardPaymentResult.unavailable;
}
