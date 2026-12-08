import '../network/api_client.dart';

/// One entry of a reference list (service category, delivery city). [inUse] is how many records point at it;
/// only the admin is told.
class ReferenceEntry {
  const ReferenceEntry({
    required this.id,
    required this.name,
    this.inUse = 0,
  });

  final int id;
  final String name;
  final int inUse;

  factory ReferenceEntry.fromJson(Map<String, dynamic> j) => ReferenceEntry(
    id: j['id'] as int,
    name: j['name'] as String,
    inUse: j['inUse'] as int? ?? 0,
  );
}

/// The server's CRUD of one reference list.
class ReferenceListApi {
  const ReferenceListApi(this._api, this._path);

  final ApiClient _api;
  final String _path;

  Future<List<ReferenceEntry>> all() async {
    final data = await _api.get<List<dynamic>>(_path);
    return data
        .map((e) => ReferenceEntry.fromJson(e as Map<String, dynamic>))
        .toList();
  }

  Future<ReferenceEntry> add(String name) async => ReferenceEntry.fromJson(
    await _api.post<Map<String, dynamic>>(_path, body: {'name': name}),
  );

  Future<void> rename(int id, String name) =>
      _api.put<dynamic>('$_path/$id', body: {'name': name});

  Future<void> delete(int id) => _api.delete<dynamic>('$_path/$id');
}
