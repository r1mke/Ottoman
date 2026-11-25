import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:ottoman_core/ottoman_core.dart';
import 'package:ottoman_desktop/widgets/list_search_field.dart';

/// The search box above every admin list (reviews included) stops at the server's limit for a search.
void main() {
  testWidgets('a search stops at FieldLimits.search characters', (
    tester,
  ) async {
    String? searched;
    await tester.pumpWidget(
      MaterialApp(
        locale: const Locale('bs'),
        localizationsDelegates: AppLocalizations.localizationsDelegates,
        supportedLocales: AppLocalizations.supportedLocales,
        home: Scaffold(
          body: ListSearchField(
            hint: 'Pretraga',
            fieldKey: const Key('search'),
            onSearch: (q) => searched = q,
          ),
        ),
      ),
    );

    await tester.enterText(
      find.byKey(const Key('search')),
      'a' * (FieldLimits.search + 25),
    );
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await tester.pump();

    expect(searched, 'a' * FieldLimits.search);
  });
}
