import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:ottoman_core/ottoman_core.dart';

Future<void> _phone(WidgetTester tester, Widget body) async {
  tester.view.devicePixelRatio = 1.0;
  tester.view.physicalSize = const Size(360, 740);
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    MaterialApp(
      theme: OttomanTheme.barbershop(),
      locale: const Locale('bs'),
      localizationsDelegates: AppLocalizations.localizationsDelegates,
      supportedLocales: AppLocalizations.supportedLocales,
      home: Scaffold(body: body),
    ),
  );
}

void main() {
  testWidgets('a confirmation popup puts both buttons on one line, half each', (
    tester,
  ) async {
    await _phone(
      tester,
      Builder(
        builder: (context) => TextButton(
          onPressed: () => confirmAction(
            context,
            title: 'Potvrda',
            message: 'Da li ste sigurni?',
            confirmLabel: 'Rezerviši',
          ),
          child: const Text('open'),
        ),
      ),
    );
    await tester.tap(find.text('open'));
    await tester.pumpAndSettle();

    final cancel = find.byKey(const Key('confirm_action_cancel'));
    final confirm = find.byKey(const Key('confirm_action'));
    expect(tester.widget(cancel), isA<OutlinedButton>());
    expect(tester.widget(confirm), isA<FilledButton>());
    expect(tester.getCenter(cancel).dy, tester.getCenter(confirm).dy);
    expect(tester.getSize(cancel).width, tester.getSize(confirm).width);
    expect(
      tester.getTopLeft(cancel).dx,
      lessThan(tester.getTopLeft(confirm).dx),
    );
    expect(tester.takeException(), isNull);
  });

  testWidgets('a long field error is shown on more than one line', (
    tester,
  ) async {
    const message =
        'Unesite broj telefona na koji vas dostavljač može nazvati prije isporuke.';
    await _phone(
      tester,
      Padding(
        padding: const EdgeInsets.all(24),
        child: TextFormField(
          autovalidateMode: AutovalidateMode.always,
          validator: (_) => message,
        ),
      ),
    );
    await tester.pumpAndSettle();

    expect(tester.getSize(find.text(message)).height, greaterThan(24));
  });
}
