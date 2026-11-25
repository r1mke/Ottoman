import 'package:flutter_test/flutter_test.dart';
import 'package:ottoman_core/ottoman_core.dart';

void main() {
  test('success is reported only when the server confirmed the payment', () {
    for (final sheet in CardPaymentResult.values) {
      expect(
        paymentOutcome(sheet, serverConfirmed: true),
        PaymentOutcome.confirmed,
        reason: '$sheet',
      );
    }
  });

  test('a sheet that says paid is not a success until the server says so', () {
    expect(
      paymentOutcome(CardPaymentResult.paid, serverConfirmed: false),
      PaymentOutcome.awaitingConfirmation,
    );
    expect(
      paymentOutcome(CardPaymentResult.failed, serverConfirmed: false),
      PaymentOutcome.awaitingConfirmation,
    );
  });

  test('a closed or unavailable sheet charged nothing', () {
    expect(
      paymentOutcome(CardPaymentResult.cancelled, serverConfirmed: false),
      PaymentOutcome.cancelled,
    );
    expect(
      paymentOutcome(CardPaymentResult.unavailable, serverConfirmed: false),
      PaymentOutcome.unavailable,
    );
  });
}
