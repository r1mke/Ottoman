import 'package:flutter/material.dart';
import 'package:ottoman_core/ottoman_core.dart';

import '../employees/employee_dialogs.dart';

/// Admin: all shop orders. The salon hands goods over (fulfil) or cancels; a paid card order is refunded on cancel.
class OrdersPage extends StatefulWidget {
  const OrdersPage({super.key, required this.shop});

  final ShopApi shop;

  @override
  State<OrdersPage> createState() => _OrdersPageState();
}

class _OrdersPageState extends State<OrdersPage> {
  String? _status;
  int _version = 0;

  /// The table shows one page; a new filter starts again from the first.
  static const _pageSize = 20;
  int _page = 1;
  int _total = 0;

  Future<Paged<ShopOrder>> _loadPage() async {
    final page = await widget.shop.orders(
      status: _status,
      page: _page,
      pageSize: _pageSize,
    );
    // Handled or removed the last item of the last page: show the last page that still exists, not an empty one.
    final target = clampPage(_page, page.totalCount, _pageSize);
    if (page.items.isEmpty && target != _page) {
      _page = target;
      if (mounted) setState(() => _total = page.totalCount);
      return _loadPage();
    }
    if (mounted && page.totalCount != _total) {
      setState(() => _total = page.totalCount);
    }
    return page;
  }

  void _refresh() => setState(() => _version++);

  void _say(String message) =>
      ScaffoldMessenger.of(context)
          .showSnackBar(SnackBar(content: Text(message)));

  /// A delivered order is handed over at the door, a pickup at the counter; the question says which.
  String _fulfilQuestion(AppLocalizations t, ShopOrder o) {
    final date = formatDay(o.createdAtUtc);
    final client = o.clientName ?? '-';
    final delivered = o.fulfilment == FulfilmentType.delivery;
    // Paid on receipt: the same step records the goods handed over and the money received.
    if (o.paymentMethod == PaymentMethod.onReceipt) {
      final total = money(t, o.totalPrice);
      return delivered
          ? t.deliverAndPaymentQuestion(date, client, total)
          : t.fulfilAndPaymentQuestion(date, client, total);
    }
    return delivered
        ? t.deliverOrderQuestion(date, client)
        : t.fulfilOrderQuestion(date, client);
  }

  Future<void> _fulfil(ShopOrder o) async {
    final t = AppLocalizations.of(context);
    final ok = await confirmAction(
      context,
      title: t.markFulfilled,
      message: _fulfilQuestion(t, o),
      confirmLabel: t.markFulfilled,
    );
    if (!ok || !mounted) return;
    try {
      await widget.shop.fulfilOrder(o.id);
    } on AppException catch (e) {
      _say(e.message);
    }
    if (mounted) _refresh();
  }

  Future<void> _cancel(ShopOrder o) async {
    final t = AppLocalizations.of(context);
    final reason = await showCancelReasonDialog(
      context,
      summary: '${o.clientName ?? ''} · ${o.itemSummary}',
      reasonRequired: true,
      title: t.cancelOrder,
      question: t.cancelOrderQuestion,
    );
    if (reason == null) return;
    try {
      await widget.shop.cancelOrder(o.id, reason: reason);
    } on AppException catch (e) {
      _say(e.message);
    }
    if (mounted) _refresh();
  }

  Future<void> _manageCities() => showDialog<void>(
    context: context,
    builder: (_) => TitleListDialog(
      list: (t) => NameList.reference(
        widget.shop.cities,
        title: t.manageCities,
        newLabel: t.newCity,
        inUseHint: t.cityInUseHint,
      ),
    ),
  );

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    final scheme = Theme.of(context).colorScheme;
    return Padding(
      padding: const EdgeInsets.fromLTRB(32, 0, 32, 24),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              SizedBox(
                width: 260,
                child: DropdownButtonFormField<String?>(
                  key: const Key('order_status_filter'),
                  isExpanded: true,
                  initialValue: _status,
                  decoration: InputDecoration(
                    labelText: t.status,
                    isDense: true,
                  ),
                  items: [
                    DropdownMenuItem(value: null, child: Text(t.allStatuses)),
                    for (final s in [
                      OrderStatus.pendingPayment,
                      OrderStatus.placed,
                      OrderStatus.fulfilled,
                      OrderStatus.cancelled,
                      OrderStatus.expired,
                    ])
                      DropdownMenuItem(
                        value: s,
                        child: Text(orderStatusLabel(t, s)),
                      ),
                  ],
                  onChanged: (v) {
                    _status = v;
                    _page = 1;
                    _refresh();
                  },
                ),
              ),
              const Spacer(),
              OutlinedButton.icon(
                key: const Key('manage_cities'),
                style: OutlinedButton.styleFrom(
                  minimumSize: const Size(140, 44),
                ),
                onPressed: _manageCities,
                icon: const Icon(Icons.location_city_outlined),
                label: Text(t.manageCities),
              ),
            ],
          ),
          const SizedBox(height: 16),
          Expanded(
            child: AsyncView<Paged<ShopOrder>>(
              key: ValueKey('$_version-$_page'),
              load: _loadPage,
              skeleton: const ListSkeleton(),
              isEmpty: (p) => p.items.isEmpty,
              emptyMessage: t.noOrders,
              builder: (context, page, _) => Card(
                clipBehavior: Clip.antiAlias,
                child: SingleChildScrollView(
                  child: SizedBox(
                    width: double.infinity,
                    child: DataTable(
                      columnSpacing: 24,
                      headingRowColor: WidgetStatePropertyAll(
                        scheme.surfaceContainerHighest,
                      ),
                      dataRowMaxHeight: 72,
                      columns: [
                        DataColumn(label: Text(t.date)),
                        DataColumn(label: Text(t.client)),
                        DataColumn(label: Text(t.products)),
                        DataColumn(label: Text(t.total), numeric: true),
                        // Short on purpose: "Način preuzimanja" did not fit its column on the default 1280 px window and overflowed by 29 px.
                        DataColumn(label: Text(t.orderFulfilmentColumn)),
                        DataColumn(label: Text(t.payment)),
                        DataColumn(label: Text(t.status)),
                        const DataColumn(label: SizedBox.shrink()),
                      ],
                      rows: [
                        for (final o in page.items)
                          DataRow(
                            key: ValueKey('order_row_${o.id}'),
                            cells: [
                              DataCell(Text(formatWhen(o.createdAtUtc))),
                              DataCell(Text(o.clientName ?? '-')),
                              DataCell(
                                ConstrainedBox(
                                  constraints: const BoxConstraints(
                                    maxWidth: 260,
                                  ),
                                  child: Text(
                                    o.itemSummary,
                                    maxLines: 2,
                                    overflow: TextOverflow.ellipsis,
                                  ),
                                ),
                              ),
                              DataCell(Text(money(t, o.totalPrice))),
                              DataCell(
                                Column(
                                  key: Key('fulfilment_${o.id}'),
                                  mainAxisAlignment: MainAxisAlignment.center,
                                  crossAxisAlignment: CrossAxisAlignment.start,
                                  children: [
                                    Text(fulfilmentLabel(t, o.fulfilment)),
                                    if (o.deliveryLine != null)
                                      ConstrainedBox(
                                        constraints: const BoxConstraints(
                                          maxWidth: 220,
                                        ),
                                        child: Tooltip(
                                          message: [
                                            o.deliveryLine!,
                                            ?o.deliveryPhone,
                                          ].join(' · '),
                                          child: Text(
                                            [
                                              o.deliveryLine!,
                                              ?o.deliveryPhone,
                                            ].join(' · '),
                                            maxLines: 1,
                                            overflow: TextOverflow.ellipsis,
                                            style: TextStyle(
                                              fontSize: 12,
                                              color: scheme.outline,
                                            ),
                                          ),
                                        ),
                                      ),
                                  ],
                                ),
                              ),
                              DataCell(
                                Column(
                                  mainAxisAlignment: MainAxisAlignment.center,
                                  crossAxisAlignment: CrossAxisAlignment.start,
                                  children: [
                                    Text(
                                      paymentMethodLabel(
                                        t,
                                        o.paymentMethod,
                                        fulfilment: o.fulfilment,
                                      ),
                                    ),
                                    if (paymentStatusLabel(
                                      t,
                                      o.paymentStatus,
                                    ).isNotEmpty)
                                      Text(
                                        paymentStatusLabel(t, o.paymentStatus),
                                        key: Key('pay_status_${o.id}'),
                                        style: TextStyle(
                                          fontSize: 12,
                                          color: scheme.outline,
                                        ),
                                      ),
                                  ],
                                ),
                              ),
                              DataCell(
                                Chip(
                                  label: Text(
                                    orderStatusLabel(t, o.status),
                                    style: TextStyle(
                                      color: orderStatusColor(scheme, o.status),
                                      fontWeight: FontWeight.w700,
                                    ),
                                  ),
                                  visualDensity: VisualDensity.compact,
                                ),
                              ),
                              DataCell(
                                Row(
                                  mainAxisSize: MainAxisSize.min,
                                  children: [
                                    if (o.status == OrderStatus.placed)
                                      IconButton.filled(
                                        key: Key('fulfil_${o.id}'),
                                        tooltip: t.markFulfilled,
                                        icon: const Icon(Icons.check),
                                        onPressed: () => _fulfil(o),
                                      ),
                                    if (o.status == OrderStatus.placed ||
                                        o.status == OrderStatus.pendingPayment)
                                      IconButton(
                                        key: Key('cancel_${o.id}'),
                                        tooltip: t.cancelOrder,
                                        icon: const Icon(Icons.close),
                                        onPressed: () => _cancel(o),
                                      ),
                                  ],
                                ),
                              ),
                            ],
                          ),
                      ],
                    ),
                  ),
                ),
              ),
            ),
          ),
          PageBar(
            page: _page,
            pageSize: _pageSize,
            total: _total,
            keyPrefix: 'orders',
            onPage: (p) => setState(() => _page = p),
          ),
        ],
      ),
    );
  }
}
