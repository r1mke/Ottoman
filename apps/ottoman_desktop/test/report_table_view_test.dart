import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:ottoman_core/ottoman_core.dart';
import 'package:ottoman_desktop/features/reports/reports_page.dart';

const _cols = [
  ReportColumn('client', 'Klijent', ColumnKind.text),
  ReportColumn('status', 'Status', ColumnKind.text),
  ReportColumn('price', 'Cijena', ColumnKind.money),
];

Future<void> _show(WidgetTester tester, ReportTable table) => tester.pumpWidget(
  MaterialApp(
    locale: const Locale('en'),
    localizationsDelegates: const [
      AppLocalizations.delegate,
      GlobalMaterialLocalizations.delegate,
      GlobalWidgetsLocalizations.delegate,
    ],
    supportedLocales: AppLocalizations.supportedLocales,
    home: Scaffold(body: ReportTableView(table: table)),
  ),
);

void main() {
  testWidgets('cancelled rows are a separate table with their own total', (
    tester,
  ) async {
    await _show(
      tester,
      ReportTable(
        'Termini',
        _cols,
        [
          ['Amir', 'Completed', 20.0],
        ],
        [null, 'Ukupno', 20.0],
        ReportTable(
          'Otkazani termini',
          _cols,
          [
            ['Emina', 'Cancelled', 15.0],
          ],
          [null, 'Ukupno', 15.0],
        ),
      ),
    );
    expect(find.byKey(const Key('report_table')), findsOneWidget);
    expect(find.byKey(const Key('report_cancelled_table')), findsOneWidget);
    expect(find.text('Otkazani termini'), findsOneWidget);
    expect(
      find.descendant(
        of: find.byKey(const Key('report_table')),
        matching: find.text('Emina'),
      ),
      findsNothing,
      reason: 'a cancelled row does not appear among the main rows',
    );
    expect(
      find.descendant(
        of: find.byKey(const Key('report_cancelled_table')),
        matching: find.text('Emina'),
      ),
      findsOneWidget,
    );
  });

  testWidgets('no cancelled table when there is nothing cancelled', (
    tester,
  ) async {
    await _show(
      tester,
      ReportTable(
        'Termini',
        _cols,
        [
          ['Amir', 'Completed', 20.0],
        ],
        null,
        ReportTable('Otkazani termini', _cols, [], null),
      ),
    );
    expect(find.byKey(const Key('report_cancelled_table')), findsNothing);
    expect(find.byKey(const Key('report_cancelled_title')), findsNothing);
  });
}
