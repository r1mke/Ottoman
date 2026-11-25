import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:ottoman_core/ottoman_core.dart';

/// The reason dialog follows CancellationRules: at least 3 and at most 300 characters as the server counts them.
void main() {
  final t = lookupAppLocalizations(const Locale('bs'));
  String? result;

  Future<void> open(WidgetTester tester) async {
    result = null;
    await tester.pumpWidget(
      MaterialApp(
        localizationsDelegates: const [
          AppLocalizations.delegate,
          GlobalMaterialLocalizations.delegate,
          GlobalWidgetsLocalizations.delegate,
          GlobalCupertinoLocalizations.delegate,
        ],
        supportedLocales: AppLocalizations.supportedLocales,
        locale: const Locale('bs'),
        home: Builder(
          builder: (context) => TextButton(
            onPressed: () async => result = await showCancelReasonDialog(
              context,
              summary: '',
              reasonRequired: true,
            ),
            child: const Text('open'),
          ),
        ),
      ),
    );
    await tester.tap(find.text('open'));
    await tester.pumpAndSettle();
  }

  testWidgets('a reason of 300 characters goes through', (tester) async {
    await open(tester);
    await tester.enterText(
      find.byKey(const Key('cancel_reason')),
      'a' * FieldLimits.reasonMax,
    );
    await tester.tap(find.byKey(const Key('confirm_cancel')));
    await tester.pumpAndSettle();
    expect(result, 'a' * FieldLimits.reasonMax);
  });

  testWidgets('emoji count twice, as on the server: 151 of them are too long', (
    tester,
  ) async {
    await open(tester);
    await tester.enterText(find.byKey(const Key('cancel_reason')), '😀' * 151);
    await tester.tap(find.byKey(const Key('confirm_cancel')));
    await tester.pumpAndSettle();
    expect(find.text(t.tooLong(FieldLimits.reasonMax)), findsOneWidget);
    expect(result, isNull);
  });

  testWidgets('a too short reason is refused with the server message', (
    tester,
  ) async {
    await open(tester);
    await tester.enterText(find.byKey(const Key('cancel_reason')), ' ab ');
    await tester.tap(find.byKey(const Key('confirm_cancel')));
    await tester.pumpAndSettle();
    expect(find.text(t.cancelReasonRequired), findsOneWidget);
    expect(result, isNull);
  });
}
