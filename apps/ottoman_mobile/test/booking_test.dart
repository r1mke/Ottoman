import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:ottoman_core/ottoman_core.dart';
import 'package:ottoman_mobile/app.dart';

class _Adapter implements HttpClientAdapter {
  _Adapter({this.fail = false});
  final bool fail;
  final calls = <String>[];

  @override
  Future<ResponseBody> fetch(
    RequestOptions o,
    Stream<Uint8List>? s,
    Future<void>? c,
  ) async {
    calls.add(o.uri.toString());
    Object? body;
    var status = 200;
    if (o.path.endsWith('/salon')) {
      body = {
        'name': 'Ottoman',
        'description': 'Opis salona',
        'address': null,
        'phone': null,
        'mapsUrl': null,
        'logoUrl': null,
        'hours': [],
      };
    } else if (o.path.contains('/gallery')) {
      body = {'items': [], 'totalCount': 0};
    } else if (o.path.endsWith('/recommendations/services')) {
      // Ranked by the server for the chosen barber; service 3 is one Kerim does not do.
      Map<String, dynamic> svc(int id, String name, num price) => {
        'id': id,
        'name': name,
        'description': null,
        'price': price,
        'durationMinutes': 30,
        'imageUrl': null,
        'isActive': true,
      };
      body = [
        {
          'item': svc(2, 'Uređivanje brade', 15),
          'reason': {
            'kind': 'Similar',
            'sourceName': 'Šišanje',
            'text': 'Slično usluzi Šišanje koju ste već koristili.',
          },
        },
        {
          'item': svc(3, 'Bojenje brade', 20),
          'reason': {
            'kind': 'Popular',
            'sourceName': null,
            'text': 'Popularno.',
          },
        },
      ];
    } else if (o.path.contains('/recommendations') ||
        o.path.contains('/reviews')) {
      body = [];
    } else if (o.path.endsWith('/login')) {
      body = {
        'accessToken': 'a',
        'refreshToken': 'r',
        'accessTokenExpiresUtc': DateTime.utc(2030).toIso8601String(),
        'user': {
          'id': 'c1',
          'email': 'x@y.z',
          'firstName': 'Ana',
          'lastName': 'Anić',
          'phone': null,
          'roles': ['Client'],
        },
      };
    } else if (o.path.endsWith('/employees')) {
      if (fail) {
        status = 500;
      } else {
        body = [
          {
            'id': 'e1',
            'firstName': 'Kerim',
            'lastName': 'Begić',
            'fullName': 'Kerim Begić',
            'title': 'Master Barber',
            'bio': 'Majstor u usponu',
            'photoUrl': null,
            'isActive': true,
            'serviceIds': [1, 2],
            'email': null,
            'phone': null,
          },
          {
            'id': 'e2',
            'firstName': 'Tarik',
            'lastName': 'Mujkić',
            'fullName': 'Tarik Mujkić',
            'title': 'Junior Barber',
            'bio': null,
            'photoUrl': null,
            'isActive': true,
            'serviceIds': [1],
            'email': null,
            'phone': null,
          },
        ];
      }
    } else if (o.path.endsWith('/services')) {
      final all = [
        {
          'id': 1,
          'name': 'Šišanje',
          'categoryIds': [10],
          'description': null,
          'price': 25,
          'durationMinutes': 30,
          'imageUrl': null,
          'isActive': true,
        },
        {
          'id': 2,
          'name': 'Uređivanje brade',
          'categoryIds': [20],
          'description': null,
          'price': 15,
          'durationMinutes': 30,
          'imageUrl': null,
          'isActive': true,
        },
        {
          'id': 3,
          'name': 'Bojenje brade',
          'description': null,
          'price': 20,
          'durationMinutes': 30,
          'imageUrl': null,
          'isActive': true,
        },
        {
          'id': 4,
          'name': 'Šišanje & brada',
          'description': null,
          'price': 35,
          'durationMinutes': 60,
          'imageUrl': null,
          'isActive': true,
          'categoryIds': [10, 20],
        },
      ];
      // The server lists only the services of the barber named in the query.
      final byBarber = {
        'e1': [1, 2, 4],
        'e2': [1],
      };
      final only = byBarber[o.queryParameters['employeeId']];
      body = only == null
          ? all
          : all.where((s) => only.contains(s['id'])).toList();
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

Future<_Adapter> _signedIn(WidgetTester tester, {bool fail = false}) async {
  tester.view.devicePixelRatio = 1.0;
  tester.view.physicalSize = const Size(420, 900);
  addTearDown(tester.view.reset);

  final adapter = _Adapter(fail: fail);
  late final AuthController auth;
  auth = AuthController(
    baseUrl: 'http://test',
    storage: MemoryTokenStorage(),
    api: ApiClient(
      baseUrl: 'http://test',
      dio: Dio()..httpClientAdapter = adapter,
      readToken: () async => auth.accessToken,
    ),
  );
  await auth.restore();
  await tester.pumpWidget(OttomanMobileApp(auth: auth));
  await tester.pumpAndSettle();
  await tester.enterText(find.byKey(const Key('login_email')), 'x@y.z');
  await tester.enterText(find.byKey(const Key('login_password')), 'pw');
  await tester.tap(find.byKey(const Key('login_submit')));
  await tester.pumpAndSettle();
  return adapter;
}

/// "Rezerviši termin" on the home tab opens the first step of booking: the choice of a barber.
Future<void> _startBooking(WidgetTester tester) async {
  await tester.tap(find.byKey(const Key('book_now')));
  await tester.pumpAndSettle();
}

Future<void> _chooseBarber(WidgetTester tester, String id) async {
  await tester.tap(find.byKey(Key('employee_$id')));
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('"Book" opens the barbers first, as in the topic application', (
    tester,
  ) async {
    await _signedIn(tester);
    await _startBooking(tester);

    expect(find.text('Kerim Begić'), findsOneWidget);
    expect(find.text('Tarik Mujkić'), findsOneWidget);
    // No service list yet: services come after the barber.
    expect(find.byKey(const Key('service_1')), findsNothing);
  });

  testWidgets('step 2 lists only the services of the chosen barber', (
    tester,
  ) async {
    final adapter = await _signedIn(tester);
    await _startBooking(tester);
    await _chooseBarber(tester, 'e2');

    expect(find.byKey(const Key('services_of_hint')), findsOneWidget);
    expect(find.textContaining('Tarik Mujkić'), findsWidgets);
    expect(find.byKey(const Key('service_1')), findsOneWidget);
    expect(find.byKey(const Key('service_2')), findsNothing);
    expect(find.byKey(const Key('service_3')), findsNothing);
    expect(
      adapter.calls.any(
        (c) => c.contains('/services') && c.contains('employeeId=e2'),
      ),
      isTrue,
    );
  });

  testWidgets('choosing services of a barber shows a running total', (
    tester,
  ) async {
    await _signedIn(tester);
    await _startBooking(tester);
    await _chooseBarber(tester, 'e1');

    expect(find.byKey(const Key('selection_total')), findsNothing);
    await tester.tap(find.byKey(const Key('service_1')));
    await tester.tap(find.byKey(const Key('service_2')));
    await tester.pump();

    expect(find.text('40.00 KM'), findsOneWidget); // 25 + 15
    expect(find.text('Ukupno: 60 min'), findsOneWidget); // 30 + 30
    expect(find.byKey(const Key('service_3')), findsNothing);
  });

  testWidgets(
    'one service per category: a combination swaps out the haircut and the beard',
    (tester) async {
      await _signedIn(tester);
      await _startBooking(tester);
      await _chooseBarber(tester, 'e1');

      bool ticked(int id) =>
          tester.widget<CheckboxListTile>(find.byKey(Key('service_$id'))).value!;
      Future<void> tap(int id) async {
        await tester.tap(find.byKey(Key('service_$id')));
        await tester.pump();
      }

      await tap(1);
      await tap(2);
      expect(ticked(1) && ticked(2), isTrue);
      // Before it is chosen, the combination says what it would replace.
      expect(
        find.textContaining('Zamjenjuje „Šišanje, Uređivanje brade”'),
        findsOneWidget,
      );

      expect(find.byKey(const Key('one_per_category_hint')), findsOneWidget);

      await tap(4);
      expect(ticked(4), isTrue);
      expect(ticked(1) || ticked(2), isFalse);
      expect(find.byKey(const Key('service_swapped')), findsOneWidget);
      expect(find.textContaining('je zamijenjena uslugom'), findsOneWidget);
      expect(find.text('35.00 KM'), findsOneWidget);
      expect(find.text('Ukupno: 60 min'), findsOneWidget);

      // Choosing the haircut again takes the combination out.
      await tap(1);
      expect(ticked(1), isTrue);
      expect(ticked(4), isFalse);
    },
  );

  testWidgets('"Continue" waits for at least one service', (tester) async {
    await _signedIn(tester);
    await _startBooking(tester);
    await _chooseBarber(tester, 'e1');

    final button = tester.widget<FilledButton>(
      find.byKey(const Key('continue')),
    );
    expect(button.onPressed, isNull);
  });

  testWidgets(
    'a failing request for the barbers shows the error state with a retry that reloads',
    (tester) async {
      final adapter = await _signedIn(tester, fail: true);
      await _startBooking(tester);

      expect(find.text('Pokušaj ponovo'), findsOneWidget);
      final before = adapter.calls
          .where((c) => c.contains('/employees'))
          .length;

      await tester.tap(find.text('Pokušaj ponovo'));
      await tester.pumpAndSettle();

      expect(
        adapter.calls.where((c) => c.contains('/employees')).length,
        before + 1,
      );
    },
  );

  testWidgets('the whole price list is still one tap away', (tester) async {
    await _signedIn(tester);
    await _startBooking(tester);

    await tester.tap(find.byKey(const Key('open_pricelist')));
    await tester.pumpAndSettle();

    expect(find.text('Šišanje'), findsOneWidget);
    expect(find.text('Bojenje brade'), findsOneWidget);
    expect(find.textContaining('25.00 KM'), findsOneWidget);
  });

  testWidgets(
    'step 2 marks a suggested service of this barber with the reason',
    (tester) async {
      final adapter = await _signedIn(tester);
      await _startBooking(tester);
      await _chooseBarber(tester, 'e1');

      expect(
        adapter.calls.any(
          (c) =>
              c.contains('/recommendations/services') &&
              c.contains('employeeId=e1'),
        ),
        isTrue,
      );
      expect(find.byKey(const Key('reco_service_2')), findsOneWidget);
      expect(
        find.text('Slično usluzi Šišanje koju ste već koristili.'),
        findsOneWidget,
      );
      // Suggested by the server but not one of this barber's services: not shown.
      expect(find.byKey(const Key('reco_service_3')), findsNothing);

      await tester.tap(find.byKey(const Key('service_2')));
      await tester.pump();
      expect(find.byKey(const Key('selection_total')), findsOneWidget);
      expect(find.text('15.00 KM'), findsOneWidget);
    },
  );
}
