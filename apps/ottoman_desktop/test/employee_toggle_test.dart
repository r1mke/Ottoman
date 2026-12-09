import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:ottoman_core/ottoman_core.dart';
import 'package:ottoman_desktop/features/employees/employees_page.dart';

const _barber = {
  'id': 'e1',
  'firstName': 'Adin',
  'lastName': 'Hasanović',
  'fullName': 'Adin Hasanović',
  'title': 'Barber',
  'titleId': 1,
  'bio': 'Fade',
  'phone': '061 111 222',
  'email': 'adin@ottoman.local',
  'isActive': true,
  'serviceIds': <int>[],
};

class _Server implements HttpClientAdapter {
  final puts = <RequestOptions>[];
  final deletes = <RequestOptions>[];

  @override
  Future<ResponseBody> fetch(
    RequestOptions o,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    if (o.method == 'PUT') puts.add(o);
    if (o.method == 'DELETE') deletes.add(o);
    return ResponseBody.fromString(
      jsonEncode(o.method == 'PUT' ? _barber : [_barber]),
      200,
      headers: {
        Headers.contentTypeHeader: [Headers.jsonContentType],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

Future<_Server> _pump(WidgetTester tester) async {
  tester.view.devicePixelRatio = 1.0;
  tester.view.physicalSize = const Size(1400, 1000);
  addTearDown(tester.view.reset);
  final server = _Server();
  await tester.pumpWidget(
    MaterialApp(
      theme: WorkspaceTheme.build(),
      locale: const Locale('bs'),
      localizationsDelegates: AppLocalizations.localizationsDelegates,
      supportedLocales: AppLocalizations.supportedLocales,
      home: Scaffold(
        body: EmployeesPage(
          catalog: CatalogApi(
            ApiClient(
              baseUrl: 'http://test',
              dio: Dio()..httpClientAdapter = server,
              readToken: () async => 'token',
            ),
          ),
        ),
      ),
    ),
  );
  await tester.pumpAndSettle();
  return server;
}

void main() {
  testWidgets(
    'delete asks first: cancelling sends nothing, confirming sends it',
    (tester) async {
      final server = await _pump(tester);
      final t = lookupAppLocalizations(const Locale('bs'));

      await tester.tap(find.byKey(const Key('delete_employee_e1')));
      await tester.pumpAndSettle();
      expect(
        find.text(t.deleteEmployeeConfirm('Adin Hasanović')),
        findsOneWidget,
      );
      await tester.tap(find.text(t.cancel));
      await tester.pumpAndSettle();
      expect(server.deletes, isEmpty);

      await tester.tap(find.byKey(const Key('delete_employee_e1')));
      await tester.pumpAndSettle();
      await tester.tap(find.text(t.delete).last);
      await tester.pumpAndSettle();
      expect(server.deletes.single.path, endsWith('/employees/e1'));
    },
  );

  testWidgets('the row icon deactivates a barber and keeps the other data', (
    tester,
  ) async {
    final server = await _pump(tester);

    await tester.tap(find.byKey(const Key('toggle_employee_e1')));
    await tester.pumpAndSettle();

    final sent = server.puts.single.data as Map;
    expect(sent['isActive'], false);
    expect(sent['bio'], 'Fade');
    expect(sent['phone'], '061 111 222');
    expect(sent['titleId'], 1);
    // Left out, so the server keeps what it has.
    expect(sent['email'], isNull);
  });
}
