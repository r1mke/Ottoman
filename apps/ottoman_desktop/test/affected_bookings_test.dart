import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:ottoman_core/ottoman_core.dart';
import 'package:ottoman_desktop/features/employees/employee_dialogs.dart';

/// The server refuses shorter hours while a booking at 15:00 would fall outside them; once it is cancelled the
/// same hours are accepted.
class _Api implements HttpClientAdapter {
  final requests = <RequestOptions>[];
  bool cancelled = false;

  int count(String method, String pathEnd) => requests
      .where((r) => r.method == method && r.path.endsWith(pathEnd))
      .length;

  static const _hours = [
    {
      'dayOfWeek': 1,
      'start': '09:00',
      'end': '17:00',
      'breakStart': null,
      'breakEnd': null,
    },
  ];

  @override
  Future<ResponseBody> fetch(
    RequestOptions o,
    Stream<Uint8List>? s,
    Future<void>? c,
  ) async {
    requests.add(o);
    Object? body;
    var status = 200;
    if (o.path.endsWith('/working-hours') && o.method == 'PUT') {
      if (cancelled) {
        body = _hours;
      } else {
        status = 409;
        body = {
          'status': 409,
          'title': 'Novo radno vrijeme ne pokriva buduće rezervacije.',
          'detail': 'Novo radno vrijeme ne pokriva buduće rezervacije (1): Ana Anić, 14.01.2030. 15:00.',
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
      }
    } else if (o.path.endsWith('/working-hours')) {
      body = _hours;
    } else if (o.path.endsWith('/reservations/7/cancel')) {
      cancelled = true;
      body = {
        'id': 7,
        'clientId': 'c1',
        'clientName': 'Ana Anić',
        'employeeId': 'e1',
        'employeeName': 'Kerim Begić',
        'startUtc': '2030-01-14T14:00:00Z',
        'endUtc': '2030-01-14T14:30:00Z',
        'localStart': '2030-01-14 15:00',
        'status': 'Cancelled',
        'totalPrice': 25,
        'totalDurationMinutes': 30,
        'items': [],
        'canCancel': false,
      };
    }
    return ResponseBody.fromString(
      jsonEncode(body),
      status,
      headers: {
        Headers.contentTypeHeader: [Headers.jsonContentType],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

void main() {
  testWidgets(
    'hours that strand a booking list it; after cancelling it the change is saved again',
    (tester) async {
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
      bool? closed;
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
          home: Builder(
            builder: (context) => Scaffold(
              body: TextButton(
                onPressed: () async => closed = await showDialog<bool>(
                  context: context,
                  builder: (_) => WorkingHoursDialog(
                    catalog: CatalogApi(client),
                    employee: barber,
                    reservations: ReservationsApi(client),
                  ),
                ),
                child: const Text('open'),
              ),
            ),
          ),
        ),
      );
      await tester.tap(find.text('open'));
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const Key('hours_save')));
      await tester.pumpAndSettle();

      // Refused: the affected booking is listed with move and cancel.
      expect(find.byKey(const Key('affected_7')), findsOneWidget);
      expect(find.textContaining('Ana Anić'), findsWidgets);
      expect(
        tester
            .widget<FilledButton>(find.byKey(const Key('affected_save_again')))
            .onPressed,
        isNull,
      );

      await tester.tap(find.byKey(const Key('affected_cancel_7')));
      await tester.pumpAndSettle();
      await tester.enterText(
        find.byKey(const Key('cancel_reason')),
        'Skraćena smjena',
      );
      await tester.tap(find.byKey(const Key('confirm_cancel')));
      await tester.pumpAndSettle();

      expect(api.count('POST', '/reservations/7/cancel'), 1);
      expect(find.byKey(const Key('affected_resolved')), findsOneWidget);

      await tester.tap(find.byKey(const Key('affected_save_again')));
      await tester.pumpAndSettle();

      expect(api.count('PUT', '/working-hours'), 2);
      expect(closed, isTrue);
    },
  );

  testWidgets(
    'hours that cannot be right are refused before anything is sent',
    (tester) async {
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
          home: Builder(
            builder: (context) => Scaffold(
              body: TextButton(
                onPressed: () => showDialog<bool>(
                  context: context,
                  builder: (_) => WorkingHoursDialog(
                    catalog: CatalogApi(client),
                    employee: barber,
                  ),
                ),
                child: const Text('open'),
              ),
            ),
          ),
        ),
      );
      await tester.tap(find.text('open'));
      await tester.pumpAndSettle();

      // Monday is the one enabled day: its end is typed before its start.
      await tester.enterText(find.byType(TextField).at(1), '08:00');
      await tester.tap(find.byKey(const Key('hours_save')));
      await tester.pumpAndSettle();

      expect(find.textContaining('poslije početka'), findsOneWidget);
      expect(api.count('PUT', '/working-hours'), 0);

      await tester.enterText(find.byType(TextField).at(1), '9:5');
      await tester.tap(find.byKey(const Key('hours_save')));
      await tester.pumpAndSettle();
      expect(find.textContaining('HH:mm'), findsWidgets);
      expect(api.count('PUT', '/working-hours'), 0);
    },
  );
}
