import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:ottoman_core/ottoman_core.dart';

Widget _app(Widget child) => MaterialApp(
  localizationsDelegates: const [
    AppLocalizations.delegate,
    GlobalMaterialLocalizations.delegate,
    GlobalWidgetsLocalizations.delegate,
    GlobalCupertinoLocalizations.delegate,
  ],
  supportedLocales: AppLocalizations.supportedLocales,
  locale: const Locale('bs'),
  home: Scaffold(body: child),
);

void main() {
  test('page count and "more to load" are computed from the server total', () {
    expect(pageCount(0, 20), 1);
    expect(pageCount(20, 20), 1);
    expect(pageCount(21, 20), 2);
    expect(hasMore(20, 45), isTrue);
    expect(hasMore(45, 45), isFalse);
  });

  testWidgets('"Load more" appends the next page and disappears at the end', (
    tester,
  ) async {
    tester.view.physicalSize = const Size(400, 4000);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    final asked = <int>[];
    await tester.pumpWidget(
      _app(
        LoadMoreList<int>(
          pageSize: 2,
          load: (page, size) async {
            asked.add(page);
            final all = [1, 2, 3];
            return Paged(all.skip((page - 1) * size).take(size).toList(), 3);
          },
          itemBuilder: (context, n, _) => Text('item $n'),
        ),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('item 2'), findsOneWidget);
    expect(find.text('item 3'), findsNothing);
    expect(find.text('Prikazano 2 od 3'), findsOneWidget);

    await tester.tap(find.byKey(const Key('load_more')));
    await tester.pumpAndSettle();

    expect(asked, [1, 2]);
    expect(find.text('item 1'), findsOneWidget); // kept
    expect(find.text('item 3'), findsOneWidget);
    expect(find.byKey(const Key('load_more')), findsNothing);
  });

  testWidgets('the page bar moves between pages and stops at both ends', (
    tester,
  ) async {
    var page = 1;
    await tester.pumpWidget(
      _app(
        StatefulBuilder(
          builder: (context, setState) => PageBar(
            page: page,
            pageSize: 20,
            total: 45,
            onPage: (p) => setState(() => page = p),
          ),
        ),
      ),
    );
    expect(find.text('45  ·  1 / 3'), findsOneWidget);
    expect(
      tester.widget<IconButton>(find.byKey(const Key('page_prev'))).onPressed,
      isNull,
    );
    await tester.tap(find.byKey(const Key('page_next')));
    await tester.pump();
    await tester.tap(find.byKey(const Key('page_next')));
    await tester.pump();
    expect(find.text('45  ·  3 / 3'), findsOneWidget);
    expect(
      tester.widget<IconButton>(find.byKey(const Key('page_next'))).onPressed,
      isNull,
    );
  });
}
