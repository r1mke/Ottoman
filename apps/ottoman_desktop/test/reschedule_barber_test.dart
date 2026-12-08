import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:ottoman_core/ottoman_core.dart';
import 'package:ottoman_desktop/features/appointments/appointment_dialogs.dart';

const _start = '2030-01-14T14:00:00Z';

Map<String, Object?> _barber(String id, String first, List<int> services) => {
  'id': id,
  'firstName': first,
  'lastName': 'Frizer',
  'fullName': '$first Frizer',
  'title': 'Barber',
  'isActive': true,
  'serviceIds': services,
};

class _Api implements HttpClientAdapter {
  _Api({this.sameTimeFree = true, this.nobodyElse = false});

  final bool sameTimeFree;
  final bool nobodyElse;
  final moves = <Map<String, dynamic>>[];

  @override
  Future<ResponseBody> fetch(
    RequestOptions o,
    Stream<Uint8List>? s,
    Future<void>? c,
  ) async {
    Object? body;
    if (o.path.endsWith('/availability')) {
      body = {
        'date': '2030-01-14',
        'durationMinutes': 30,
        'totalPrice': 25,
        'allTimes': true,
        'starts': sameTimeFree ? [_start] : <String>[],
        'localTimes': sameTimeFree ? ['15:00'] : <String>[],
      };
    } else if (o.path.endsWith('/reschedule')) {
      moves.add(o.data as Map<String, dynamic>);
      body = _reservation;
    } else {
      body = [
        _barber('e1', 'Odlazni', [1]),
        if (!nobodyElse) _barber('e2', 'Zamjena', [1, 2]),
        _barber('e3', 'Drugo', [2]), // does not do the booked service
      ];
    }
    return ResponseBody.fromString(
      jsonEncode(body),
      200,
      headers: {
        Headers.contentTypeHeader: [Headers.jsonContentType],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

const _reservation = {
  'id': 7,
  'clientId': 'c1',
  'clientName': 'Ana Anić',
  'employeeId': 'e1',
  'employeeName': 'Odlazni Frizer',
  'startUtc': _start,
  'endUtc': '2030-01-14T14:30:00Z',
  'localStart': '2030-01-14 15:00',
  'status': 'Confirmed',
  'totalPrice': 25,
  'totalDurationMinutes': 30,
  'items': [
    {'serviceId': 1, 'name': 'Šišanje', 'price': 25, 'durationMinutes': 30},
  ],
  'canCancel': true,
};

Future<void> _open(
  WidgetTester tester,
  _Api api, {
  String? leaving = 'e1',
}) async {
  tester.view.devicePixelRatio = 1.0;
  tester.view.physicalSize = const Size(1400, 1000);
  addTearDown(tester.view.reset);
  final client = ApiClient(
    baseUrl: 'http://test',
    dio: Dio()..httpClientAdapter = api,
    readToken: () async => 't',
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
        body: RescheduleDialog(
          catalog: CatalogApi(client),
          reservations: ReservationsApi(client),
          reservation: Reservation.fromJson(_reservation),
          leavingEmployeeId: leaving,
        ),
      ),
    ),
  );
  await tester.pumpAndSettle();
}

Future<void> _openBarbers(WidgetTester tester) async {
  await tester.tap(find.byKey(const Key('reschedule_employee')));
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('offers only a barber who can take it over and keeps the time', (
    tester,
  ) async {
    final api = _Api();
    await _open(tester, api);
    expect(
      tester
          .widget<FilledButton>(find.byKey(const Key('reschedule_save')))
          .onPressed,
      isNull,
    );

    await _openBarbers(tester);
    expect(find.text('Odlazni Frizer'), findsNothing);
    expect(find.text('Drugo Frizer'), findsNothing);
    await tester.tap(find.text('Zamjena Frizer').last);
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const Key('reschedule_same_time')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('reschedule_save')));
    await tester.pumpAndSettle();

    expect(api.moves.single['employeeId'], 'e2');
    expect(
      DateTime.parse(api.moves.single['startUtc'] as String),
      DateTime.parse(_start),
    );
  });

  testWidgets('says when the other barber is taken at that time', (
    tester,
  ) async {
    await _open(tester, _Api(sameTimeFree: false));

    await _openBarbers(tester);
    await tester.tap(find.text('Zamjena Frizer').last);
    await tester.pumpAndSettle();

    expect(find.byKey(const Key('reschedule_same_time')), findsNothing);
    expect(find.byKey(const Key('reschedule_same_time_taken')), findsOneWidget);
  });

  testWidgets('explains when nobody else does these services', (tester) async {
    await _open(tester, _Api(nobodyElse: true));

    expect(find.byKey(const Key('reschedule_no_barber')), findsOneWidget);
    expect(find.textContaining('(Šišanje)'), findsOneWidget);
    expect(find.textContaining('otkažite termin'), findsOneWidget);
  });

  testWidgets('an ordinary move says that only the same barber is possible', (
    tester,
  ) async {
    await _open(tester, _Api(nobodyElse: true), leaving: null);

    expect(find.byKey(const Key('reschedule_employee')), findsOneWidget);
    expect(find.byKey(const Key('reschedule_only_current')), findsOneWidget);
  });

  testWidgets('no such note when somebody else can take it', (tester) async {
    await _open(tester, _Api(), leaving: null);

    expect(find.byKey(const Key('reschedule_only_current')), findsNothing);
  });
}
