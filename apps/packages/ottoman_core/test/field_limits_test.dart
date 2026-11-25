import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:ottoman_core/ottoman_core.dart';

/// The apps' limits are a copy of the server's (src/Ottoman.Domain). This reads the C# constants and fails when the
/// two drift apart, so a form never accepts what the server refuses (or refuses what it accepts).
void main() {
  Map<String, int> constants(String relative) {
    final file = File('../../../src/Ottoman.Domain/$relative');
    final found = <String, int>{};
    for (final m in RegExp(
      r'public const int (\w+) = ([\d_]+);',
    ).allMatches(file.readAsStringSync())) {
      found[m[1]!] = int.parse(m[2]!.replaceAll('_', ''));
    }
    return found;
  }

  test('FieldLimits matches Ottoman.Domain.FieldLimits', () {
    final server = constants('FieldLimits.cs');
    final app = <String, int>{
      'PersonName': FieldLimits.personName,
      'Email': FieldLimits.email,
      'Phone': FieldLimits.phone,
      'PasswordMin': FieldLimits.passwordMin,
      'PasswordMax': FieldLimits.passwordMax,
      'Bio': FieldLimits.bio,
      'SalonName': FieldLimits.salonName,
      'SalonDescription': FieldLimits.salonDescription,
      'SalonAddress': FieldLimits.salonAddress,
      'MapsUrl': FieldLimits.mapsUrl,
      'SocialUrl': FieldLimits.socialUrl,
      'ServiceName': FieldLimits.serviceName,
      'ServiceDescription': FieldLimits.serviceDescription,
      'ProductName': FieldLimits.productName,
      'ProductDescription': FieldLimits.productDescription,
      'ShortName': FieldLimits.shortName,
      'GalleryCaption': FieldLimits.galleryCaption,
      'AnnouncementTitle': FieldLimits.announcementTitle,
      'AnnouncementBody': FieldLimits.announcementBody,
      'ReviewComment': FieldLimits.reviewComment,
      'ReviewReply': FieldLimits.reviewReply,
      'Note': FieldLimits.note,
      'Search': FieldLimits.search,
      'ServicePriceMax': FieldLimits.servicePriceMax,
      'ProductPriceMax': FieldLimits.productPriceMax,
      'StockMax': FieldLimits.stockMax,
      'ServiceMinutesMin': FieldLimits.serviceMinutesMin,
      'ServiceMinutesMax': FieldLimits.serviceMinutesMax,
    };
    for (final e in app.entries) {
      expect(server[e.key], e.value, reason: e.key);
    }
  });

  test(
    'reason and delivery limits match CancellationRules and DeliveryRules',
    () {
      final reason = constants('Reservations/CancellationRules.cs');
      expect(reason['MinReasonLength'], FieldLimits.reasonMin);
      expect(reason['MaxReasonLength'], FieldLimits.reasonMax);

      final delivery = constants('Orders/DeliveryRules.cs');
      expect(delivery['MaxAddressLength'], FieldLimits.deliveryAddressMax);
      expect(delivery['MinAddressLength'], FieldLimits.deliveryAddressMin);
      expect(delivery['MaxCityLength'], FieldLimits.deliveryCityMax);
      expect(delivery['MinCityLength'], FieldLimits.deliveryCityMin);
    },
  );
}
