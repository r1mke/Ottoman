import '../network/api_client.dart';
import 'catalog_models.dart';
import 'reference_list.dart';

/// Services, employees and availability endpoints.
class CatalogApi {
  CatalogApi(this._api);

  final ApiClient _api;

  // ---- barber titles (admin)

  Future<List<EmployeeTitle>> employeeTitles() async {
    final data = await _api.get<List<dynamic>>('/api/v1/employee-titles');
    return data
        .map((e) => EmployeeTitle.fromJson(e as Map<String, dynamic>))
        .toList();
  }

  Future<EmployeeTitle> addEmployeeTitle(String name) async =>
      EmployeeTitle.fromJson(
        await _api.post<Map<String, dynamic>>(
          '/api/v1/employee-titles',
          body: {'name': name},
        ),
      );

  /// Renames a title; the barbers who have it keep it under the new name.
  Future<EmployeeTitle> updateEmployeeTitle(int id, String name) async =>
      EmployeeTitle.fromJson(
        await _api.put<Map<String, dynamic>>(
          '/api/v1/employee-titles/$id',
          body: {'name': name},
        ),
      );

  Future<void> deleteEmployeeTitle(int id) =>
      _api.delete<dynamic>('/api/v1/employee-titles/$id');

  /// For widgets that read a list this class does not wrap.
  ApiClient get api => _api;

  // ---- service categories

  ReferenceListApi get serviceCategories =>
      ReferenceListApi(_api, '/api/v1/service-categories');

  // ---- services

  Future<List<Service>> services({
    String? employeeId,
    bool includeInactive = false,
    String? search,
  }) async {
    final data = await _api.get<List<dynamic>>(
      '/api/v1/services',
      query: {
        'employeeId': ?employeeId,
        if (includeInactive) 'includeInactive': true,
        if (search != null && search.isNotEmpty) 'search': search,
      },
    );
    return data
        .map((e) => Service.fromJson(e as Map<String, dynamic>))
        .toList();
  }

  Future<Service> saveService({
    int? id,
    required String name,
    String? description,
    required double price,
    required int durationMinutes,
    bool isActive = true,
    List<int>? categoryIds,
  }) async {
    final body = {
      'name': name,
      'description': description,
      'price': price,
      'durationMinutes': durationMinutes,
      'isActive': isActive,
      // Left out when null, so the server keeps the service's categories.
      'categoryIds': ?categoryIds,
    };
    final data = id == null
        ? await _api.post<Map<String, dynamic>>('/api/v1/services', body: body)
        : await _api.put<Map<String, dynamic>>(
            '/api/v1/services/$id',
            body: body,
          );
    return Service.fromJson(data);
  }

  Future<void> deactivateService(int id) =>
      _api.delete<dynamic>('/api/v1/services/$id');

  Future<Service> setServiceImage(
    int id,
    List<int> bytes,
    String filename,
  ) async => Service.fromJson(
    await _api.put<Map<String, dynamic>>(
      '/api/v1/services/$id/image',
      body: imageForm(bytes, filename),
    ),
  );

  Future<Service> clearServiceImage(int id) async => Service.fromJson(
    await _api.delete<Map<String, dynamic>>('/api/v1/services/$id/image'),
  );

  Future<Employee> setEmployeePhoto(
    String id,
    List<int> bytes,
    String filename,
  ) async => Employee.fromJson(
    await _api.put<Map<String, dynamic>>(
      '/api/v1/employees/$id/photo',
      body: imageForm(bytes, filename),
    ),
  );

  Future<Employee> clearEmployeePhoto(String id) async => Employee.fromJson(
    await _api.delete<Map<String, dynamic>>('/api/v1/employees/$id/photo'),
  );

  // ---- employees

  /// Ends a barber's sign-in lock (too many wrong passwords) at once. Admin only.
  Future<void> unlockEmployee(String id) =>
      _api.post<dynamic>('/api/v1/users/$id/unlock');

  /// Sets a new password without the old one and ends every session of the barber. Admin only.
  Future<void> setEmployeePassword(String id, String newPassword) =>
      _api.post<dynamic>(
        '/api/v1/users/$id/password',
        body: {'newPassword': newPassword},
      );

  Future<List<Employee>> employees({
    bool includeInactive = false,
    String? search,
  }) async {
    final data = await _api.get<List<dynamic>>(
      '/api/v1/employees',
      query: {
        if (includeInactive) 'includeInactive': true,
        if (search != null && search.isNotEmpty) 'search': search,
      },
    );
    return data
        .map((e) => Employee.fromJson(e as Map<String, dynamic>))
        .toList();
  }

  Future<Employee> createEmployee({
    required String firstName,
    required String lastName,
    required String email,
    String? phone,
    required String password,
    required int titleId,
    String? gender,
    String? bio,
    List<int> serviceIds = const [],
    String? address,
    int? cityId,
  }) async => Employee.fromJson(
    await _api.post<Map<String, dynamic>>(
      '/api/v1/employees',
      body: {
        'firstName': firstName,
        'lastName': lastName,
        'email': email,
        'phone': phone,
        'password': password,
        'titleId': titleId,
        'gender': gender,
        'bio': bio,
        'serviceIds': serviceIds,
        'address': address,
        'cityId': cityId,
      },
    ),
  );

  Future<Employee> updateEmployee(
    String id, {
    required String firstName,
    required String lastName,
    String? email,
    String? phone,
    required int titleId,
    String? gender,
    double? photoZoom,
    String? bio,
    required bool isActive,
    String? address,
    int? cityId,
  }) async => Employee.fromJson(
    await _api.put<Map<String, dynamic>>(
      '/api/v1/employees/$id',
      body: {
        'firstName': firstName,
        'lastName': lastName,
        'email': email,
        'phone': phone,
        'titleId': titleId,
        'gender': gender,
        'photoZoom': photoZoom,
        'bio': bio,
        'isActive': isActive,
        // Left out when not given: the server keeps what it has.
        'address': ?address,
        'cityId': ?cityId,
      },
    ),
  );

  /// Soft delete: gone from the apps, the history stays. Refused while there are future bookings.
  Future<void> deleteEmployee(String id) =>
      _api.delete<void>('/api/v1/employees/$id');

  Future<Employee> setEmployeeServices(String id, List<int> serviceIds) async =>
      Employee.fromJson(
        await _api.put<Map<String, dynamic>>(
          '/api/v1/employees/$id/services',
          body: {'serviceIds': serviceIds},
        ),
      );

  Future<List<WorkingHours>> workingHours(String id) async {
    final data = await _api.get<List<dynamic>>(
      '/api/v1/employees/$id/working-hours',
    );
    return data
        .map((e) => WorkingHours.fromJson(e as Map<String, dynamic>))
        .toList();
  }

  Future<List<WorkingHours>> setWorkingHours(
    String id,
    List<WorkingHours> days,
  ) async {
    final data = await _api.put<List<dynamic>>(
      '/api/v1/employees/$id/working-hours',
      body: {'days': days.map((d) => d.toJson()).toList()},
    );
    return data
        .map((e) => WorkingHours.fromJson(e as Map<String, dynamic>))
        .toList();
  }

  // ---- time off

  /// The barber's time off (admin, or the barber for themselves), nearest first as the server returns it.
  Future<List<TimeOff>> timeOff(String employeeId) async {
    final data = await _api.get<List<dynamic>>(
      '/api/v1/employees/$employeeId/time-off',
    );
    return data
        .map((e) => TimeOff.fromJson(e as Map<String, dynamic>))
        .toList();
  }

  /// Adds time off. Over bookings the server answers 409 with the list ([BookingClash.fromError]); with [force] it
  /// adds the time off anyway, the bookings stay and each client is notified.
  Future<TimeOff> addTimeOff(
    String employeeId, {
    required DateTime startUtc,
    required DateTime endUtc,
    String? reason,
    bool force = false,
  }) async => TimeOff.fromJson(
    await _api.post<Map<String, dynamic>>(
      '/api/v1/employees/$employeeId/time-off',
      body: {
        'startUtc': startUtc.toUtc().toIso8601String(),
        'endUtc': endUtc.toUtc().toIso8601String(),
        'reason': reason,
        'force': force,
      },
    ),
  );

  Future<void> removeTimeOff(String employeeId, int timeOffId) =>
      _api.delete<dynamic>('/api/v1/employees/$employeeId/time-off/$timeOffId');

  // ---- availability

  /// [date] is the salon-local calendar date. [allTimes] lists every 5-minute start.
  Future<Availability> availability({
    required String employeeId,
    required DateTime date,
    required List<int> serviceIds,
    bool allTimes = false,
    int? excludeReservationId,
  }) async {
    final d =
        '${date.year.toString().padLeft(4, '0')}-'
        '${date.month.toString().padLeft(2, '0')}-'
        '${date.day.toString().padLeft(2, '0')}';
    return Availability.fromJson(
      await _api.get<Map<String, dynamic>>(
        '/api/v1/employees/$employeeId/availability',
        query: {
          'date': d,
          'serviceIds': serviceIds,
          'allTimes': allTimes,
          'excludeReservationId': ?excludeReservationId,
        },
      ),
    );
  }

  /// Which days of [month] can still be booked for [serviceIds] (same rules as [availability]).
  Future<MonthAvailability> monthAvailability({
    required String employeeId,
    required DateTime month,
    required List<int> serviceIds,
  }) async {
    final d =
        '${month.year.toString().padLeft(4, '0')}-'
        '${month.month.toString().padLeft(2, '0')}-01';
    return MonthAvailability.fromJson(
      await _api.get<Map<String, dynamic>>(
        '/api/v1/employees/$employeeId/availability/month',
        query: {'month': d, 'serviceIds': serviceIds},
      ),
    );
  }
}
