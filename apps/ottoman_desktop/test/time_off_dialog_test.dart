import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:ottoman_core/ottoman_core.dart';
import 'package:ottoman_desktop/features/employees/time_off_dialog.dart';

/// The server lists the time off, refuses a period over a booking (409 with the booking) and adds it when forced.
class _Api implements HttpClientAdapter {
  final requests = <RequestOptions>[];
  final items = <Map<String, Object?>>[];

  Iterable<RequestOptions> posts() => requests.where((r) => r.method == 'POST');

  @override
  Future<ResponseBody> fetch(
    RequestOptions o,
    Stream<Uint8List>? s,
    Future<void>? c,
  ) async {
    requests.add(o);
    Object? body;
    var status = 200;
    if (o.method == 'GET') {
      body = items;
    } else if (o.method == 'POST') {
      final data = o.data as Map<String, dynamic>;
      if (data['force'] != true) {
        status = 409;
        body = {
          'status': 409,
          'title': 'Odsustvo se preklapa s rezervacijama.',
          'detail': 'Odsustvo se preklapa s aktivnim rezervacijama (1): Ana Anić, 14.01.2030. 15:00.',
          'clashes': [
            {
              'reservationId': 7,
              'clientName': 'Ana Anić',
              'startUtc': '2030-01-14T14:00:00Z',
              'endUtc': '2030-01-14T14:30:00Z',
              'localStart': '14.01.2030. 15:00',
            },
          ],
        };
      } else {
        final added = {
          'id': items.length + 1,
          'startUtc': data['startUtc'],
          'endUtc': data['endUtc'],
          'reason': data['reason'],
        };
        items.add(added);
        body = added;
      }
    } else if (o.method == 'DELETE') {
      items.clear();
      status = 204;
    }
    return ResponseBody.fromString(
      status == 204 ? '' : jsonEncode(body),
      status,
      headers: {
        Headers.contentTypeHeader: [Headers.jsonContentType],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

Future<_Api> _open(WidgetTester tester) async {
  tester.view.devicePixelRatio = 1.0;
  tester.view.physicalSize = const Size(1400, 1000);
  addTearDown(tester.view.reset);
  final api = _Api();
  final client = ApiClient(
    baseUrl: 'http://test',
    dio: Dio()..httpClientAdapter = api,
    readToken: () async => 't',
  );
  const barber = Employee(
    id: 'e1',
    firstName: 'Kerim',
    lastName: 'Begić',
    title: 'Barber',
    isActive: true,
    serviceIds: [],
  );
  await tester.pumpWidget(
    MaterialApp(
      theme: WorkspaceTheme.build(),
      localizationsDelegates: const [
        AppLocalizations.delegate,
        GlobalMaterialLocalizations.delegate,
        GlobalWidgetsLocalizations.delegate,
        GlobalCupertinoLocalizations.delegate,
      ],
      supportedLocales: AppLocalizations.supportedLocales,
      locale: const Locale('bs'),
      home: Scaffold(
        body: Builder(
          builder: (context) => TextButton(
            onPressed: () => showDialog<void>(
              context: context,
              builder: (_) =>
                  TimeOffDialog(catalog: CatalogApi(client), employee: barber),
            ),
            child: const Text('open'),
          ),
        ),
      ),
    ),
  );
  await tester.tap(find.text('open'));
  await tester.pumpAndSettle();
  return api;
}

/// The date fields cannot be typed in: they open the date picker. OK takes the offered day (today, and for the end
/// the chosen start).
Future<void> _pickOffered(WidgetTester tester, String field) async {
  await tester.tap(find.byKey(Key(field)));
  await tester.pumpAndSettle();
  final ok = MaterialLocalizations.of(
    tester.element(find.byType(DatePickerDialog)),
  ).okButtonLabel;
  await tester.tap(find.text(ok));
  await tester.pumpAndSettle();
}

Future<void> _fill(
  WidgetTester tester, {
  String fromTime = '09:00',
  String toTime = '17:00',
}) async {
  await _pickOffered(tester, 'timeoff_from_date');
  await _pickOffered(tester, 'timeoff_to_date');
  await tester.enterText(find.byKey(const Key('timeoff_from_time')), fromTime);
  await tester.enterText(find.byKey(const Key('timeoff_to_time')), toTime);
}

void main() {
  testWidgets(
    'dates come from the picker; a missing date or an end before the start sends nothing',
    (tester) async {
      final api = await _open(tester);
      expect(find.byKey(const Key('timeoff_none')), findsOneWidget);
      expect(
        tester
            .widget<TextField>(find.byKey(const Key('timeoff_from_date')))
            .readOnly,
        isTrue,
      );
      await tester.tap(find.byKey(const Key('timeoff_add')));
      await tester.pumpAndSettle();
      expect(
        find.text('Odaberite datume, a vrijeme unesite u obliku HH:mm.'),
        findsOneWidget,
      );
      await _fill(tester, fromTime: '17:00', toTime: '09:00');
      await tester.tap(find.byKey(const Key('timeoff_add')));
      await tester.pumpAndSettle();
      expect(
        find.text('Kraj odsustva mora biti poslije početka.'),
        findsOneWidget,
      );
      expect(api.posts(), isEmpty);
    },
  );

  testWidgets(
    'over a booking the server refuses and lists it; "Dodaj ipak" asks, then sends force',
    (tester) async {
      final api = await _open(tester);
      await _fill(tester);
      await tester.tap(find.byKey(const Key('timeoff_add')));
      await tester.pumpAndSettle();
      expect(
        find.textContaining('Ana Anić, 14.01.2030. 15:00'),
        findsOneWidget,
      );
      expect(api.posts().single.data['force'], false);
      expect(api.items, isEmpty);

      await tester.tap(find.byKey(const Key('timeoff_force')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('confirm_action')));
      await tester.pumpAndSettle();
      expect(api.posts().last.data['force'], true);
      expect(api.items, hasLength(1));
      expect(find.text('Odsustvo je dodato.'), findsOneWidget);
      expect(find.byKey(const Key('timeoff_1')), findsOneWidget);
    },
  );

  testWidgets('a time off is removed only after confirming', (tester) async {
    final api = await _open(tester);
    await _fill(tester);
    await tester.tap(find.byKey(const Key('timeoff_add')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('timeoff_force')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('confirm_action')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('timeoff_delete_1')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('confirm_action_cancel')));
    await tester.pumpAndSettle();
    expect(api.requests.where((r) => r.method == 'DELETE'), isEmpty);
    await tester.tap(find.byKey(const Key('timeoff_delete_1')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('confirm_action')));
    await tester.pumpAndSettle();
    expect(api.requests.where((r) => r.method == 'DELETE'), hasLength(1));
    expect(find.byKey(const Key('timeoff_none')), findsOneWidget);
  });
}
