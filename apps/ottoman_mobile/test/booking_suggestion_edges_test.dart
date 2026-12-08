import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:ottoman_core/ottoman_core.dart';
import 'package:ottoman_mobile/features/booking/employees_tab.dart';

const _barber = {
  'id': 'e1',
  'firstName': 'Muhamed-Emin',
  'lastName': 'Hadžiabdulahović',
  'fullName': 'Muhamed-Emin Hadžiabdulahović',
  'title': 'Master Barber',
  'bio': 'Specijalista za fade i klasična brijanja',
  'isActive': true,
  'serviceIds': <int>[1],
};

class _Server implements HttpClientAdapter {
  _Server({required this.suggestionsFail});

  final bool suggestionsFail;

  @override
  Future<ResponseBody> fetch(
    RequestOptions o,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    final suggestions = o.path.contains('/recommendations/');
    final Object body = suggestions
        ? [
            {
              'item': _barber,
              'reason': {
                'kind': 'SimilarToInterest',
                'text':
                    'Jer ste bili kod frizera sa sličnim uslugama i ocijenili '
                    'ste ga odlično nakon svakog od posljednjih nekoliko termina.',
              },
            },
          ]
        : o.path.contains('/employees')
        ? [_barber]
        : o.path.contains('/summary')
        ? <String, dynamic>{}
        : <dynamic>[];
    return ResponseBody.fromString(
      jsonEncode(body),
      suggestions && suggestionsFail ? 500 : 200,
      headers: {
        Headers.contentTypeHeader: [Headers.jsonContentType],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

Future<void> _pump(WidgetTester tester, {bool suggestionsFail = false}) async {
  tester.view.devicePixelRatio = 1.0;
  tester.view.physicalSize = const Size(360, 740);
  addTearDown(tester.view.reset);
  final api = ApiClient(
    baseUrl: 'http://test',
    dio: Dio()..httpClientAdapter = _Server(suggestionsFail: suggestionsFail),
    readToken: () async => 'token',
  );
  await tester.pumpWidget(
    MaterialApp(
      locale: const Locale('bs'),
      localizationsDelegates: AppLocalizations.localizationsDelegates,
      supportedLocales: AppLocalizations.supportedLocales,
      home: Scaffold(
        body: EmployeesTab(
          catalog: CatalogApi(api),
          reservations: ReservationsApi(api),
          reviews: ReviewsApi(api),
          recommendations: RecommendationsApi(api),
          onBooked: () {},
        ),
      ),
    ),
  );
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('a long name and reason fit the card on a 360 dp phone', (
    tester,
  ) async {
    await _pump(tester);

    expect(find.byKey(const Key('reco_employee_e1')), findsOneWidget);
    expect(tester.takeException(), isNull); // an overflow would land here
  });

  testWidgets('barbers are still listed when suggestions fail', (tester) async {
    await _pump(tester, suggestionsFail: true);

    expect(find.byKey(const Key('employee_e1')), findsOneWidget);
    expect(find.byKey(const Key('reco_employee_e1')), findsNothing);
  });
}
