import 'package:flutter/material.dart';
import 'package:ottoman_core/ottoman_core.dart';

import '../images/picture_editor.dart';

/// Create or edit a product. Stock is entered only for a new product; afterwards it changes through
/// [StockDialog] (atomic on the server) so it can never overwrite what a concurrent order just took.
class ProductDialog extends StatefulWidget {
  const ProductDialog({
    super.key,
    required this.shop,
    required this.brands,
    required this.categories,
    this.product,
    this.chooser = const FileImageChooser(),
  });

  final ShopApi shop;
  final List<Brand> brands;
  final List<Category> categories;
  final Product? product;
  final ImageChooser chooser;

  @override
  State<ProductDialog> createState() => _ProductDialogState();
}

class _ProductDialogState extends State<ProductDialog> {
  static List<EditablePicture> _pictures(Product p) => [
    for (final i in p.images) EditablePicture(i.id, i.url),
  ];

  final _form = GlobalKey<FormState>();
  late final _name = TextEditingController(text: widget.product?.name);
  late final _description = TextEditingController(
    text: widget.product?.description,
  );
  late final _price = TextEditingController(
    text: widget.product?.price.toStringAsFixed(2),
  );
  late final _sale = TextEditingController(
    text: widget.product?.salePrice?.toStringAsFixed(2),
  );
  late final _stock = TextEditingController(
    text: widget.product?.stock.toString() ?? '0',
  );
  late final _threshold = TextEditingController(
    text: widget.product?.lowStockThreshold?.toString(),
  );
  late int? _brandId = widget.product?.brandId;
  late int? _categoryId = widget.product?.categoryId;
  late bool _active = widget.product?.isActive ?? true;
  late int _onStock = widget.product?.stock ?? 0;
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    for (final c in [_name, _description, _price, _sale, _stock, _threshold]) {
      c.dispose();
    }
    super.dispose();
  }

  Future<void> _adjustStock() async {
    final updated = await showDialog<Product>(
      context: context,
      builder: (_) => StockDialog(
        shop: widget.shop,
        product: widget.product!,
        current: _onStock,
      ),
    );
    if (updated != null && mounted) setState(() => _onStock = updated.stock);
  }

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await widget.shop.saveProduct(
        id: widget.product?.id,
        name: _name.text.trim(),
        description: _description.text.trim().isEmpty
            ? null
            : _description.text.trim(),
        brandId: _brandId,
        categoryId: _categoryId,
        price: double.parse(_price.text.replaceAll(',', '.')),
        salePrice: _sale.text.trim().isEmpty
            ? null
            : double.parse(_sale.text.replaceAll(',', '.')),
        // The server ignores it for an existing product: stock changes only through the stock dialog.
        stock: widget.product == null ? int.parse(_stock.text) : _onStock,
        lowStockThreshold: _threshold.text.trim().isEmpty
            ? null
            : int.parse(_threshold.text),
        isActive: _active,
      );
      if (mounted) Navigator.pop(context, true);
    } on AppException catch (e) {
      if (mounted) setState(() => _error = e.detail);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    // Stock and its threshold: 0 to FieldLimits.stockMax, as the server takes them.
    String? wholeNumber(String? v) =>
        Validators.wholeNumber(t, v, max: FieldLimits.stockMax);

    return AlertDialog(
      title: DialogHeader(widget.product == null ? t.newProduct : t.edit),
      content: SizedBox(
        width: 460,
        child: Form(
          key: _form,
          child: SingleChildScrollView(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                TextFormField(
                  key: const Key('prod_name'),
                  controller: _name,
                  maxLength: FieldLimits.productName,
                  decoration: InputDecoration(labelText: t.name),
                  validator: (v) => Validators.text(
                    t,
                    v,
                    max: FieldLimits.productName,
                    required: true,
                  ),
                ),
                const SizedBox(height: 12),
                Row(
                  children: [
                    Expanded(
                      child: DropdownButtonFormField<int?>(
                        isExpanded: true,
                        initialValue: _categoryId,
                        decoration: InputDecoration(labelText: t.category),
                        items: [
                          DropdownMenuItem(value: null, child: Text(t.none)),
                          for (final c in widget.categories)
                            DropdownMenuItem(value: c.id, child: Text(c.name)),
                        ],
                        onChanged: (v) => _categoryId = v,
                      ),
                    ),
                    const SizedBox(width: 12),
                    Expanded(
                      child: DropdownButtonFormField<int?>(
                        isExpanded: true,
                        initialValue: _brandId,
                        decoration: InputDecoration(labelText: t.brand),
                        items: [
                          DropdownMenuItem(value: null, child: Text(t.none)),
                          for (final b in widget.brands)
                            DropdownMenuItem(value: b.id, child: Text(b.name)),
                        ],
                        onChanged: (v) => _brandId = v,
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 12),
                TextFormField(
                  key: const Key('prod_description'),
                  controller: _description,
                  decoration: InputDecoration(labelText: t.description),
                  maxLines: 2,
                  maxLength: FieldLimits.productDescription,
                  validator: (v) => Validators.text(
                    t,
                    v,
                    max: FieldLimits.productDescription,
                  ),
                ),
                const SizedBox(height: 12),
                Row(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Expanded(
                      child: TextFormField(
                        key: const Key('prod_price'),
                        controller: _price,
                        keyboardType: const TextInputType.numberWithOptions(
                          decimal: true,
                        ),
                        decoration: InputDecoration(
                          labelText: '${t.price} (${t.currencyShort})',
                        ),
                        validator: (v) => Validators.price(
                          t,
                          v,
                          max: FieldLimits.productPriceMax.toDouble(),
                        ),
                      ),
                    ),
                    const SizedBox(width: 12),
                    Expanded(
                      child: TextFormField(
                        key: const Key('prod_sale'),
                        controller: _sale,
                        keyboardType: const TextInputType.numberWithOptions(
                          decimal: true,
                        ),
                        decoration: InputDecoration(
                          labelText: '${t.salePrice} (${t.currencyShort})',
                          helperText: t.salePriceHint,
                          helperMaxLines: 2,
                        ),
                        validator: (v) {
                          if (v == null || v.trim().isEmpty) return null;
                          // Same shape as the price (above 0, two decimals), and lower than it.
                          final shape = Validators.price(
                            t,
                            v,
                            max: FieldLimits.productPriceMax.toDouble(),
                          );
                          if (shape != null) return shape;
                          final n = double.parse(v.trim().replaceAll(',', '.'));
                          final regular = double.tryParse(
                            _price.text.trim().replaceAll(',', '.'),
                          );
                          return (regular != null && n >= regular)
                              ? t.salePriceTooHigh
                              : null;
                        },
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 12),
                if (widget.product == null)
                  Row(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Expanded(
                        child: TextFormField(
                          key: const Key('prod_stock'),
                          controller: _stock,
                          keyboardType: TextInputType.number,
                          decoration: InputDecoration(
                            labelText: t.initialStock,
                          ),
                          validator: wholeNumber,
                        ),
                      ),
                      const SizedBox(width: 12),
                      Expanded(
                        child: TextFormField(
                          key: const Key('prod_threshold'),
                          controller: _threshold,
                          keyboardType: TextInputType.number,
                          decoration: InputDecoration(
                            labelText: t.lowStockThreshold,
                          ),
                          validator: (v) => (v == null || v.trim().isEmpty)
                              ? null
                              : wholeNumber(v),
                        ),
                      ),
                    ],
                  ),
                if (widget.product != null) ...[
                  const SizedBox(height: 12),
                  Container(
                    padding: const EdgeInsets.fromLTRB(14, 8, 8, 8),
                    decoration: BoxDecoration(
                      border: Border.all(color: WorkspaceColors.line),
                      borderRadius: BorderRadius.circular(12),
                    ),
                    child: Row(
                      children: [
                        const Icon(Icons.inventory_2_outlined, size: 20),
                        const SizedBox(width: 10),
                        Expanded(
                          child: Text(
                            t.inStockCount(_onStock),
                            key: const Key('prod_on_stock'),
                            style: const TextStyle(fontWeight: FontWeight.w700),
                          ),
                        ),
                        OutlinedButton.icon(
                          key: const Key('prod_restock'),
                          onPressed: _busy ? null : _adjustStock,
                          icon: const Icon(Icons.add_box_outlined, size: 18),
                          label: Text(t.restock),
                        ),
                      ],
                    ),
                  ),
                  const SizedBox(height: 12),
                  TextFormField(
                    key: const Key('prod_threshold'),
                    controller: _threshold,
                    keyboardType: TextInputType.number,
                    decoration: InputDecoration(labelText: t.lowStockThreshold),
                    validator: (v) =>
                        (v == null || v.trim().isEmpty) ? null : wholeNumber(v),
                  ),
                ],
                const SizedBox(height: 8),
                if (widget.product == null)
                  Align(
                    alignment: Alignment.centerLeft,
                    child: Text(
                      t.savePictureFirst,
                      style: Theme.of(context).textTheme.bodySmall,
                    ),
                  )
                else
                  PictureEditor(
                    key: const Key('product_pictures'),
                    chooser: widget.chooser,
                    maxCount: 8,
                    fallbackIcon: Icons.inventory_2_outlined,
                    pictures: _pictures(widget.product!),
                    onAdd: (img) async => _pictures(
                      await widget.shop.addProductImage(
                        widget.product!.id,
                        img.bytes,
                        img.name,
                      ),
                    ),
                    onRemove: (p) async => _pictures(
                      await widget.shop.removeProductImage(
                        widget.product!.id,
                        p.id as int,
                      ),
                    ),
                  ),
                SwitchListTile(
                  contentPadding: EdgeInsets.zero,
                  title: Text(t.active),
                  value: _active,
                  onChanged: (v) => setState(() => _active = v),
                ),
                if (_error != null)
                  Align(
                    alignment: Alignment.centerLeft,
                    child: Text(
                      _error!,
                      key: const Key('prod_error'),
                      style: TextStyle(
                        color: Theme.of(context).colorScheme.error,
                      ),
                    ),
                  ),
              ],
            ),
          ),
        ),
      ),
      actions: [
        TextButton(
          onPressed: _busy ? null : () => Navigator.pop(context),
          child: Text(t.cancel),
        ),
        FilledButton(
          key: const Key('prod_save'),
          style: FilledButton.styleFrom(minimumSize: const Size(120, 44)),
          onPressed: _busy ? null : _save,
          child: Text(t.save),
        ),
      ],
    );
  }
}

/// Restock (positive) or write off (negative) in one atomic server-side step.
class StockDialog extends StatefulWidget {
  const StockDialog({
    super.key,
    required this.shop,
    required this.product,
    this.current,
  });

  final ShopApi shop;
  final Product product;

  /// The stock to show when it is newer than the one in [product].
  final int? current;

  @override
  State<StockDialog> createState() => _StockDialogState();
}

class _StockDialogState extends State<StockDialog> {
  final _delta = TextEditingController();
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _delta.dispose();
    super.dispose();
  }

  Future<void> _apply() async {
    final t = AppLocalizations.of(context);
    final delta = int.tryParse(_delta.text.trim());
    // Not zero, and at most FieldLimits.stockMax either way (the server's range).
    if (delta == null || delta == 0 || delta.abs() > FieldLimits.stockMax) {
      setState(() => _error = t.invalidNumber);
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final updated = await widget.shop.adjustStock(widget.product.id, delta);
      if (mounted) Navigator.pop(context, updated);
    } on AppException catch (e) {
      if (mounted) setState(() => _error = e.detail);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    return AlertDialog(
      title: DialogHeader('${t.restock}: ${widget.product.name}'),
      content: SizedBox(
        width: 360,
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(t.inStockCount(widget.current ?? widget.product.stock)),
            const SizedBox(height: 12),
            TextField(
              key: const Key('stock_delta'),
              controller: _delta,
              autofocus: true,
              keyboardType: const TextInputType.numberWithOptions(signed: true),
              // "-100000" is the longest change the server accepts.
              maxLength: 7,
              decoration: InputDecoration(
                labelText: t.stockChange,
                counterText: '',
              ),
              onSubmitted: (_) => _apply(),
            ),
            if (_error != null)
              Padding(
                padding: const EdgeInsets.only(top: 8),
                child: Text(
                  _error!,
                  key: const Key('stock_error'),
                  style: TextStyle(color: Theme.of(context).colorScheme.error),
                ),
              ),
          ],
        ),
      ),
      actions: [
        TextButton(
          onPressed: _busy ? null : () => Navigator.pop(context),
          child: Text(t.cancel),
        ),
        FilledButton(
          key: const Key('stock_apply'),
          style: FilledButton.styleFrom(minimumSize: const Size(120, 44)),
          onPressed: _busy ? null : _apply,
          child: Text(t.save),
        ),
      ],
    );
  }
}

/// Manage brands or categories: add, rename, delete (products keep existing without them).
class NamesDialog extends StatefulWidget {
  const NamesDialog.brands({
    super.key,
    required this.shop,
    this.chooser = const FileImageChooser(),
  }) : isBrands = true;
  const NamesDialog.categories({super.key, required this.shop})
    : isBrands = false,
      chooser = const FileImageChooser();

  final ShopApi shop;
  final bool isBrands;
  final ImageChooser chooser;

  @override
  State<NamesDialog> createState() => _NamesDialogState();
}

class _NamesDialogState extends State<NamesDialog> {
  final _new = TextEditingController();
  List<({int id, String name, String? logoUrl})>? _items;
  bool _changed = false;
  String? _error;

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    _new.dispose();
    super.dispose();
  }

  Future<void> _load() async {
    try {
      final items = widget.isBrands
          ? (await widget.shop.brands())
                .map((b) => (id: b.id, name: b.name, logoUrl: b.logoUrl))
                .toList()
          : (await widget.shop.categories())
                .map((c) => (id: c.id, name: c.name, logoUrl: null as String?))
                .toList();
      if (mounted) setState(() => _items = items);
    } on AppException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Future<void> _run(Future<void> Function() action) async {
    setState(() => _error = null);
    try {
      await action();
      _changed = true;
      await _load();
    } on AppException catch (e) {
      if (mounted) setState(() => _error = e.detail);
    }
  }

  Future<void> _add() async {
    final name = _new.text.trim();
    if (name.isEmpty) return;
    await _run(() async {
      if (widget.isBrands) {
        await widget.shop.saveBrand(name: name);
      } else {
        await widget.shop.saveCategory(name: name);
      }
      _new.clear();
    });
  }

  Future<void> _setLogo(int id) async {
    final image = await widget.chooser.choose();
    if (image == null) return;
    await _run(() async {
      await widget.shop.setBrandLogo(id, image.bytes, image.name);
    });
  }

  Future<void> _rename(int id, String current) async {
    final name = await showDialog<String>(
      context: context,
      builder: (_) => _RenameDialog(current: current),
    );
    if (name == null || name.isEmpty || name == current) return;
    await _run(() async {
      if (widget.isBrands) {
        await widget.shop.saveBrand(id: id, name: name);
      } else {
        await widget.shop.saveCategory(id: id, name: name);
      }
    });
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    return AlertDialog(
      title: DialogHeader(widget.isBrands ? t.brands : t.categories),
      content: SizedBox(
        width: 520,
        height: 460,
        child: Column(
          children: [
            Row(
              children: [
                Expanded(
                  child: TextField(
                    key: const Key('names_new'),
                    controller: _new,
                    maxLength: FieldLimits.shortName,
                    decoration: InputDecoration(
                      labelText: t.name,
                      counterText: '',
                    ),
                    onSubmitted: (_) => _add(),
                  ),
                ),
                const SizedBox(width: 8),
                FilledButton(
                  key: const Key('names_add'),
                  style: FilledButton.styleFrom(
                    minimumSize: const Size(80, 44),
                  ),
                  onPressed: _add,
                  child: Text(t.add),
                ),
              ],
            ),
            if (_error != null)
              Padding(
                padding: const EdgeInsets.only(top: 8),
                child: Text(
                  _error!,
                  key: const Key('names_error'),
                  style: TextStyle(color: Theme.of(context).colorScheme.error),
                ),
              ),
            const SizedBox(height: 8),
            Expanded(
              child: _items == null
                  ? const Center(child: CircularProgressIndicator())
                  : ListView(
                      children: [
                        for (final item in _items!)
                          ListTile(
                            key: Key('name_row_${item.id}'),
                            dense: true,
                            leading: widget.isBrands
                                ? ClipRRect(
                                    borderRadius: BorderRadius.circular(8),
                                    child: item.logoUrl == null
                                        ? Container(
                                            key: Key('logo_none_${item.id}'),
                                            width: 40,
                                            height: 40,
                                            color: Theme.of(context)
                                                .colorScheme
                                                .surfaceContainerHighest,
                                            child: const Icon(
                                              Icons.image_outlined,
                                              size: 20,
                                            ),
                                          )
                                        : Container(
                                            key: Key('logo_${item.id}'),
                                            width: 40,
                                            height: 40,
                                            color: const Color(0xFFF4F4F6),
                                            padding: const EdgeInsets.all(3),
                                            child: Image.network(
                                              item.logoUrl!,
                                              fit: BoxFit.contain,
                                              errorBuilder: (_, _, _) =>
                                                  const Icon(
                                                    Icons.broken_image,
                                                  ),
                                            ),
                                          ),
                                  )
                                : null,
                            title: Text(item.name),
                            trailing: Row(
                              mainAxisSize: MainAxisSize.min,
                              children: [
                                if (widget.isBrands) ...[
                                  IconButton(
                                    key: Key('logo_upload_${item.id}'),
                                    tooltip: t.brandLogoUpload,
                                    icon: const Icon(Icons.upload_outlined),
                                    onPressed: () => _setLogo(item.id),
                                  ),
                                  if (item.logoUrl != null)
                                    IconButton(
                                      key: Key('logo_clear_${item.id}'),
                                      tooltip: t.brandLogoRemove,
                                      icon: const Icon(
                                        Icons.hide_image_outlined,
                                      ),
                                      onPressed: () => _run(
                                        () async =>
                                            widget.shop.clearBrandLogo(item.id),
                                      ),
                                    ),
                                ],
                                IconButton(
                                  tooltip: t.edit,
                                  icon: const Icon(Icons.edit_outlined),
                                  onPressed: () => _rename(item.id, item.name),
                                ),
                                IconButton(
                                  key: Key('name_delete_${item.id}'),
                                  tooltip: t.delete,
                                  icon: const Icon(Icons.delete_outline),
                                  onPressed: () async {
                                    final ok = await confirmAction(
                                      context,
                                      title: t.delete,
                                      message: t.confirmDeleteNamed(item.name),
                                      confirmLabel: t.delete,
                                    );
                                    if (!ok) return;
                                    await _run(
                                      () => widget.isBrands
                                          ? widget.shop.deleteBrand(item.id)
                                          : widget.shop.deleteCategory(item.id),
                                    );
                                  },
                                ),
                              ],
                            ),
                          ),
                      ],
                    ),
            ),
          ],
        ),
      ),
      actions: [
        FilledButton(
          key: const Key('names_close'),
          style: FilledButton.styleFrom(minimumSize: const Size(100, 44)),
          onPressed: () => Navigator.pop(context, _changed),
          child: Text(t.save),
        ),
      ],
    );
  }
}

/// Owns its controller so it is disposed with the dialog, not while the dialog is still animating away.
class _RenameDialog extends StatefulWidget {
  const _RenameDialog({required this.current});

  final String current;

  @override
  State<_RenameDialog> createState() => _RenameDialogState();
}

class _RenameDialogState extends State<_RenameDialog> {
  late final _controller = TextEditingController(text: widget.current);

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    return AlertDialog(
      title: DialogHeader(t.edit),
      content: TextField(
        key: const Key('rename_field'),
        controller: _controller,
        autofocus: true,
        maxLength: FieldLimits.shortName,
        decoration: InputDecoration(labelText: t.name),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.pop(context),
          child: Text(t.cancel),
        ),
        FilledButton(
          key: const Key('rename_ok'),
          onPressed: () => Navigator.pop(context, _controller.text.trim()),
          child: Text(t.save),
        ),
      ],
    );
  }
}
