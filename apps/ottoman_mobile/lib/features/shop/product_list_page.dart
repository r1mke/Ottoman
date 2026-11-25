import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:ottoman_core/ottoman_core.dart';

import 'cart_page.dart';
import 'my_orders_page.dart';
import 'product_card.dart';
import 'product_detail_page.dart';

/// "My orders" and the basket (with a count badge): the two shortcuts every shop screen carries.
class ShopActions extends StatelessWidget {
  const ShopActions({
    super.key,
    required this.shop,
    required this.cart,
    required this.cardPayment,
  });

  final ShopApi shop;
  final CartController cart;
  final CardPaymentLauncher cardPayment;

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    return Row(
      mainAxisSize: MainAxisSize.min,
      children: [
        IconButton(
          key: const Key('open_orders'),
          tooltip: t.myOrders,
          icon: const Icon(Icons.receipt_long_outlined),
          onPressed: () => Navigator.of(context).push(
            MaterialPageRoute<void>(
              builder: (_) =>
                  MyOrdersPage(shop: shop, cardPayment: cardPayment),
            ),
          ),
        ),
        ListenableBuilder(
          listenable: cart,
          builder: (context, _) => IconButton(
            key: const Key('open_cart'),
            tooltip: t.cart,
            icon: Badge(
              isLabelVisible: !cart.isEmpty,
              label: Text('${cart.itemCount}'),
              child: const Icon(Icons.shopping_cart_outlined),
            ),
            onPressed: () {
              ScaffoldMessenger.of(context).hideCurrentSnackBar();
              Navigator.of(context).push(
                MaterialPageRoute<void>(
                  builder: (_) => CartPage(
                    shop: shop,
                    cart: cart,
                    cardPayment: cardPayment,
                  ),
                ),
              );
            },
          ),
        ),
      ],
    );
  }
}

/// A list of products with search and sorting, optionally narrowed to a category, a brand or what is on sale.
/// Search, filters and sorting happen on the server; the basket stays on the device.
class ProductListPage extends StatefulWidget {
  const ProductListPage({
    super.key,
    required this.title,
    required this.shop,
    required this.cart,
    required this.reviews,
    required this.recommendations,
    this.cardPayment = const UnavailableCardPayment(),
    this.categoryId,
    this.brandId,
    this.onSale = false,
    this.sort = 'Name',
    this.search = '',
    this.showCategoryFilter = false,
    this.sectionId,
  });

  final String title;
  final ShopApi shop;
  final CartController cart;
  final ReviewsApi reviews;
  final RecommendationsApi recommendations;
  final CardPaymentLauncher cardPayment;
  final int? categoryId;
  final int? brandId;
  final bool onSale;
  final String sort;
  final String search;

  /// The row of category chips: for the general list ("all products", a search), not for a list that is already
  /// about one category or brand.
  final bool showCategoryFilter;

  /// Lists what one shop section holds (what its card opens). All of it is reachable:
  /// search and sort happen on the server over the whole section, page by page.
  final int? sectionId;

  @override
  State<ProductListPage> createState() => _ProductListPageState();
}

class _ProductListPageState extends State<ProductListPage> {
  late final _search = TextEditingController(text: widget.search);
  late int? _categoryId = widget.categoryId;
  late String _sort = widget.sort;
  int _version = 0;
  late final Future<List<Category>> _categories = widget.showCategoryFilter
      ? widget.shop.categories()
      : Future.value(const <Category>[]);

  @override
  void dispose() {
    _search.dispose();
    super.dispose();
  }

  void _reload() => setState(() => _version++);

  void _addToCart(Product p) {
    final t = AppLocalizations.of(context);
    final ok = widget.cart.add(p);
    ScaffoldMessenger.of(context)
      ..hideCurrentSnackBar()
      ..showSnackBar(
        SnackBar(
          content: Text(ok ? '${p.name} · ${t.cart}' : t.limitReached),
          duration: const Duration(seconds: 2),
        ),
      );
  }

  void _open(Product p) => Navigator.of(context).push(
    MaterialPageRoute<void>(
      builder: (_) => ProductDetailPage(
        product: p,
        cart: widget.cart,
        reviews: widget.reviews,
        recommendations: widget.recommendations,
      ),
    ),
  );

  // ---- a section's own list: every product it holds, a page at a time; the server searches and sorts the whole
  // set, so nothing beyond the first page is out of reach.

  Widget _sectionList(AppLocalizations t) => LoadMoreList<Product>(
    // A new search or order starts again from the first page.
    key: ValueKey('section-$_version-$_sort-${_search.text.trim()}'),
    load: (page, size) => widget.shop.sectionProducts(
      widget.sectionId!,
      search: _search.text,
      sort: _sort,
      page: page,
      pageSize: size,
    ),
    skeleton: const ListSkeleton(rowHeight: 96),
    emptyMessage: t.noData,
    padding: const EdgeInsets.fromLTRB(16, 8, 16, 16),
    itemBuilder: (context, p, _) => ProductCard(
      product: p,
      onAdd: () => _addToCart(p),
      onOpen: () => _open(p),
    ),
  );

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    return Scaffold(
      appBar: AppBar(
        title: Text(widget.title),
        actions: [
          ShopActions(
            shop: widget.shop,
            cart: widget.cart,
            cardPayment: widget.cardPayment,
          ),
        ],
      ),
      body: Column(
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 4, 8, 0),
            child: Row(
              children: [
                Expanded(
                  child: TextField(
                    key: const Key('product_search'),
                    inputFormatters: [
                      LengthLimitingTextInputFormatter(FieldLimits.search),
                    ],
                    controller: _search,
                    textInputAction: TextInputAction.search,
                    decoration: InputDecoration(
                      hintText: t.searchHint,
                      prefixIcon: const Icon(Icons.search),
                      isDense: true,
                    ),
                    onSubmitted: (_) => _reload(),
                  ),
                ),
                PopupMenuButton<String>(
                  key: const Key('product_sort'),
                  tooltip: t.sortBy,
                  icon: const Icon(Icons.sort),
                  initialValue: _sort,
                  onSelected: (v) {
                    _sort = v;
                    _reload(); // the server sorts, for a section list too
                  },
                  itemBuilder: (_) => [
                    PopupMenuItem(value: 'Name', child: Text(t.sortName)),
                    PopupMenuItem(
                      value: 'PriceAsc',
                      child: Text(t.sortPriceAsc),
                    ),
                    PopupMenuItem(
                      value: 'PriceDesc',
                      child: Text(t.sortPriceDesc),
                    ),
                    PopupMenuItem(value: 'Newest', child: Text(t.sortNewest)),
                  ],
                ),
              ],
            ),
          ),
          if (widget.showCategoryFilter)
            SizedBox(
              height: 56,
              child: FutureBuilder<List<Category>>(
                future: _categories,
                builder: (context, snap) {
                  final categories = snap.data ?? const <Category>[];
                  return ListView(
                    scrollDirection: Axis.horizontal,
                    padding: const EdgeInsets.symmetric(
                      horizontal: 16,
                      vertical: 8,
                    ),
                    children: [
                      Padding(
                        padding: const EdgeInsets.only(right: 8),
                        child: ChoiceChip(
                          label: Text(t.allCategories),
                          selected: _categoryId == null,
                          onSelected: (_) {
                            _categoryId = null;
                            _reload();
                          },
                        ),
                      ),
                      for (final c in categories)
                        Padding(
                          padding: const EdgeInsets.only(right: 8),
                          child: ChoiceChip(
                            key: Key('category_${c.id}'),
                            label: Text(c.name),
                            selected: _categoryId == c.id,
                            onSelected: (_) {
                              _categoryId = c.id;
                              _reload();
                            },
                          ),
                        ),
                    ],
                  );
                },
              ),
            ),
          Expanded(
            child: widget.sectionId != null
                ? _sectionList(t)
                : AsyncView<Paged<Product>>(
                    key: ValueKey(_version),
                    load: () => widget.shop.products(
                      search: _search.text,
                      categoryId: _categoryId,
                      brandId: widget.brandId,
                      onSale: widget.onSale,
                      sort: _sort,
                      pageSize: 50,
                    ),
                    skeleton: const ListSkeleton(rowHeight: 96),
                    isEmpty: (p) => p.items.isEmpty,
                    emptyMessage: t.noData,
                    builder: (context, page, reload) => RefreshIndicator(
                      onRefresh: reload,
                      child: ListView.separated(
                        padding: const EdgeInsets.fromLTRB(16, 8, 16, 16),
                        itemCount: page.items.length,
                        separatorBuilder: (_, _) => const SizedBox(height: 12),
                        itemBuilder: (context, i) => ProductCard(
                          product: page.items[i],
                          onAdd: () => _addToCart(page.items[i]),
                          onOpen: () => _open(page.items[i]),
                        ),
                      ),
                    ),
                  ),
          ),
        ],
      ),
    );
  }
}
