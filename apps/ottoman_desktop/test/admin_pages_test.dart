import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:ottoman_core/ottoman_core.dart';
import 'package:ottoman_desktop/app.dart';

class _Recorder implements HttpClientAdapter {
  final requests = <RequestOptions>[];

  RequestOptions? lastWhere(String method, String pathEnd) => requests.reversed
      .where((r) => r.method == method && r.path.endsWith(pathEnd))
      .firstOrNull;

  @override
  Future<ResponseBody> fetch(
    RequestOptions o,
    Stream<Uint8List>? s,
    Future<void>? c,
  ) async {
    requests.add(o);
    Object? body;
    var status = 200;
    final p = o.path;
    if (p.endsWith('/login')) {
      body = {
        'accessToken': 'a',
        'refreshToken': 'r',
        'accessTokenExpiresUtc': DateTime.utc(2030).toIso8601String(),
        'user': {
          'id': 'admin1',
          'email': 'a@b.c',
          'firstName': 'Ad',
          'lastName': 'Min',
          'phone': null,
          'roles': ['Admin'],
        },
      };
    } else if (p.endsWith('/service-categories')) {
      status = o.method == 'POST' ? 201 : 200;
      body = o.method == 'POST'
          ? {'id': 30, 'name': 'Masaža', 'inUse': 0}
          : [
              {'id': 10, 'name': 'Šišanje', 'inUse': 1},
              {'id': 20, 'name': 'Brada', 'inUse': 0},
            ];
    } else if (p.endsWith('/services') && o.method == 'GET') {
      body = [
        {
          'id': 1,
          'name': 'Šišanje',
          'description': null,
          'price': 25,
          'durationMinutes': 30,
          'imageUrl': null,
          'isActive': true,
        },
        {
          'id': 2,
          'name': 'Stara usluga',
          'description': null,
          'price': 10,
          'durationMinutes': 15,
          'imageUrl': null,
          'isActive': false,
        },
      ];
    } else if (p.endsWith('/services') && o.method == 'POST') {
      status = 201;
      body = {
        'id': 9,
        'name': 'X',
        'description': null,
        'price': 1,
        'durationMinutes': 5,
        'imageUrl': null,
        'isActive': true,
      };
    } else if (p.endsWith('/employees') && o.method == 'GET') {
      body = [
        {
          'id': 'e1',
          'firstName': 'Kerim',
          'lastName': 'Begić',
          'fullName': 'Kerim Begić',
          'title': 'Master Barber',
          'bio': null,
          'photoUrl': null,
          'isActive': true,
          'serviceIds': [1],
          'email': 'kerim@x.y',
          'phone': null,
        },
      ];
    } else if (p.endsWith('/services') && o.method == 'PUT') {
      body = {
        'id': 'e1',
        'firstName': 'Kerim',
        'lastName': 'Begić',
        'fullName': 'Kerim Begić',
        'title': 'Master Barber',
        'bio': null,
        'photoUrl': null,
        'isActive': true,
        'serviceIds': [1, 2],
        'email': null,
        'phone': null,
      };
    } else {
      status = 204;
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

Future<_Recorder> _adminShell(WidgetTester tester) async {
  tester.view.devicePixelRatio = 1.0;
  tester.view.physicalSize = const Size(1500, 1000);
  addTearDown(tester.view.reset);

  final rec = _Recorder();
  late final AuthController auth;
  auth = AuthController(
    baseUrl: 'http://test',
    storage: MemoryTokenStorage(),
    allowedRoles: {Roles.admin, Roles.employee},
    api: ApiClient(
      baseUrl: 'http://test',
      dio: Dio()..httpClientAdapter = rec,
      readToken: () async => auth.accessToken,
    ),
  );
  await auth.restore();
  await tester.pumpWidget(
    OttomanDesktopApp(
      auth: auth,
      profiles: SavedProfiles(MemorySavedProfilesStore()),
    ),
  );
  await tester.pumpAndSettle();
  await tester.enterText(find.byKey(const Key('login_email')), 'a@b.c');
  await tester.enterText(find.byKey(const Key('login_password')), 'pw');
  await tester.tap(find.byKey(const Key('login_submit')));
  await tester.pumpAndSettle();
  return rec;
}

void main() {
  testWidgets('services page lists active and inactive services', (
    tester,
  ) async {
    await _adminShell(tester);

    await tester.tap(find.text('Usluge').first);
    await tester.pumpAndSettle();

    expect(find.text('Šišanje'), findsOneWidget);
    expect(find.text('Stara usluga'), findsOneWidget);
    expect(find.text('Neaktivno'), findsOneWidget);
    expect(
      find.byKey(const Key('service_picture_1')),
      findsOneWidget,
      reason: 'services show their picture too',
    );
  });

  testWidgets(
    'a duration that is not a multiple of 5 is rejected before any request',
    (tester) async {
      final rec = await _adminShell(tester);
      await tester.tap(find.text('Usluge').first);
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const Key('add_service')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('svc_name')), 'Nova');
      await tester.enterText(find.byKey(const Key('svc_price')), '12,50');
      await tester.enterText(find.byKey(const Key('svc_duration')), '7');
      await tester.tap(find.byKey(const Key('svc_save')));
      await tester.pumpAndSettle();

      expect(
        find.text('Trajanje mora biti višekratnik od 5 minuta.'),
        findsOneWidget,
      );
      expect(rec.lastWhere('POST', '/services'), isNull);
    },
  );

  testWidgets(
    'a service longer than 480 minutes or priced above 10 000 is refused here, as on the server',
    (tester) async {
      final rec = await _adminShell(tester);
      await tester.tap(find.text('Usluge').first);
      await tester.pumpAndSettle();
      final t = lookupAppLocalizations(const Locale('bs'));

      await tester.tap(find.byKey(const Key('add_service')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('svc_name')), 'Nova');
      await tester.enterText(find.byKey(const Key('svc_price')), '10000,50');
      await tester.enterText(find.byKey(const Key('svc_duration')), '485');
      await tester.tap(find.byKey(const Key('svc_save')));
      await tester.pumpAndSettle();

      expect(find.text(t.invalidPrice), findsOneWidget);
      expect(find.text(t.invalidWholeNumber(5, 480)), findsOneWidget);
      expect(rec.lastWhere('POST', '/services'), isNull);
    },
  );

  testWidgets('saving a valid service posts a normalised body', (tester) async {
    final rec = await _adminShell(tester);
    await tester.tap(find.text('Usluge').first);
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const Key('add_service')));
    await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const Key('svc_name')), '  Nova  ');
    await tester.enterText(
      find.byKey(const Key('svc_price')),
      '12,50',
    ); // comma decimal
    await tester.enterText(find.byKey(const Key('svc_duration')), '45');
    await tester.tap(find.byKey(const Key('svc_save')));
    await tester.pumpAndSettle();

    final post = rec.lastWhere('POST', '/services')!;
    expect(post.data, {
      'name': 'Nova',
      'description': null,
      'price': 12.5,
      'durationMinutes': 45,
      'isActive': true,
      'categoryIds': <int>[],
    });
    expect(find.byKey(const Key('svc_save')), findsNothing); // dialog closed
  });

  testWidgets('a combination is saved with all of its categories', (
    tester,
  ) async {
    final rec = await _adminShell(tester);
    await tester.tap(find.text('Usluge').first);
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const Key('add_service')));
    await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const Key('svc_name')), 'Paket');
    await tester.enterText(find.byKey(const Key('svc_price')), '40');
    await tester.enterText(find.byKey(const Key('svc_duration')), '60');
    for (final id in [10, 20]) {
      await tester.ensureVisible(find.byKey(Key('svc_category_$id')));
      await tester.tap(find.byKey(Key('svc_category_$id')));
      await tester.pump();
    }
    await tester.tap(find.byKey(const Key('svc_save')));
    await tester.pumpAndSettle();

    expect(rec.lastWhere('POST', '/services')!.data['categoryIds'], [10, 20]);
  });

  testWidgets('categories are added from the service form and picked at once', (
    tester,
  ) async {
    final rec = await _adminShell(tester);
    await tester.tap(find.text('Usluge').first);
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('add_service')));
    await tester.pumpAndSettle();

    await tester.ensureVisible(find.byKey(const Key('svc_manage_categories')));
    await tester.tap(find.byKey(const Key('svc_manage_categories')));
    await tester.pumpAndSettle();
    // A category in use cannot be deleted.
    expect(
      tester
          .widget<IconButton>(find.byKey(const Key('title_delete_10')))
          .onPressed,
      isNull,
    );
    await tester.enterText(find.byKey(const Key('title_new')), 'Masaža');
    await tester.tap(find.byKey(const Key('title_add')));
    await tester.pumpAndSettle();
    expect(rec.lastWhere('POST', '/service-categories')!.data, {
      'name': 'Masaža',
    });
  });

  testWidgets('the services and employees lists search on the server', (
    tester,
  ) async {
    final rec = await _adminShell(tester);

    await tester.tap(find.text('Usluge').first);
    await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const Key('service_search')), ' fade ');
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await tester.pumpAndSettle();
    expect(
      rec.lastWhere('GET', '/services')!.queryParameters['search'],
      'fade',
    );

    await tester.tap(find.text('Uposlenici').first);
    await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const Key('employee_search')), 'Kerim');
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await tester.pumpAndSettle();
    expect(
      rec.lastWhere('GET', '/employees')!.queryParameters['search'],
      'Kerim',
    );

    // Clearing shows the whole list again.
    await tester.tap(find.byTooltip('Obriši pretragu'));
    await tester.pumpAndSettle();
    expect(
      rec.lastWhere('GET', '/employees')!.queryParameters.containsKey('search'),
      isFalse,
    );
  });

  testWidgets('assigning services sends the full selected set', (tester) async {
    final rec = await _adminShell(tester);
    await tester.tap(find.text('Uposlenici').first);
    await tester.pumpAndSettle();
    expect(find.text('Kerim Begić'), findsOneWidget);

    await tester.tap(find.byKey(const Key('assign_btn_e1')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('assign_2')));
    await tester.pump();
    await tester.tap(find.byKey(const Key('assign_save')));
    await tester.pumpAndSettle();

    final put = rec.requests
        .where(
          (r) => r.method == 'PUT' && r.path.endsWith('/employees/e1/services'),
        )
        .single;
    expect((put.data as Map)['serviceIds'], unorderedEquals([1, 2]));
  });
}
