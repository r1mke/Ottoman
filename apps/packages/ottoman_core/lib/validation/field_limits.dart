/// How long or how large a typed value may be. A copy of FieldLimits in Ottoman.Domain (the server's validators and
/// the database columns use those), so a value a form accepts is never refused by the server.
/// Keep the two in step: a change here without the server (or the other way round) is a bug.
abstract final class FieldLimits {
  // People
  static const personName = 100;
  static const email = 254;
  static const phone = 30;
  static const passwordMin = 8;
  static const passwordMax = 128;
  static const bio = 500;

  // Salon
  static const salonName = 150;
  static const salonDescription = 1000;
  static const salonAddress = 300;
  static const mapsUrl = 500;
  static const socialUrl = 300;

  // Catalog
  static const serviceName = 150;
  static const serviceDescription = 1000;
  static const productName = 200;
  static const productDescription = 2000;

  /// A brand, product category, haircut style or barber title.
  static const shortName = 100;
  static const galleryCaption = 200;

  /// The reason of a barber's time off.
  static const timeOffReason = 200;

  // Messages and free text
  static const announcementTitle = 120;
  static const announcementBody = 2000;
  static const reviewComment = 1000;
  static const reviewReply = 1000;

  /// The client's note on a booking or an order.
  static const note = 500;

  /// A reason for cancelling or declining (CancellationRules on the server).
  static const reasonMin = 3;
  static const reasonMax = 300;

  // Delivery (DeliveryRules on the server)
  static const deliveryAddressMin = 5;
  static const deliveryAddressMax = 200;
  static const deliveryCityMin = 2;
  static const deliveryCityMax = 80;

  /// A search term typed above a list.
  static const search = 100;

  // Numbers
  static const servicePriceMax = 10000;
  static const productPriceMax = 100000;
  static const stockMax = 100000;
  static const serviceMinutesMin = 5;
  static const serviceMinutesMax = 480;
  static const serviceMinutesStep = 5;
}
