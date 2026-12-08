import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:ottoman_core/ottoman_core.dart';

Service _s(int id, List<int> categories) => Service(
  id: id,
  name: 'U$id',
  price: 10,
  durationMinutes: 30,
  isActive: true,
  categoryIds: categories,
);

void main() {
  // 1 haircut, 2 long hair, 3 haircut & beard, 4 beard, 5 no category.
  final picking = ServicePicking([
    _s(1, [10]),
    _s(2, [10]),
    _s(3, [10, 20]),
    _s(4, [20]),
    _s(5, []),
  ]);

  test('one service of each category: another one of the kind swaps it', () {
    final chosen = <int>{};
    picking.add(chosen, 1);
    picking.add(chosen, 4);
    picking.add(chosen, 5);
    expect(chosen, {1, 4, 5});

    picking.add(chosen, 2);
    expect(chosen, {2, 4, 5});

    expect(picking.replacedBy(3, chosen).map((s) => s.id), [2, 4]);
    picking.add(chosen, 3);
    expect(chosen, {3, 5});
  });

  test('a number typed with the country code gets its plus', () {
    TextEditingValue type(String text) => const PhoneInputFormatter()
        .formatEditUpdate(
          TextEditingValue.empty,
          TextEditingValue(
            text: text,
            selection: TextSelection.collapsed(offset: text.length),
          ),
        );

    expect(type('38761123456').text, '+38761123456');
    expect(type('38761123456').selection.end, '+38761123456'.length);
    for (final same in ['061 123 456', '+387 61 123 456', '00387 61', '38']) {
      expect(type(same).text, same);
    }
  });
}
