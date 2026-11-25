import 'dart:async';

import 'package:flutter/material.dart';

import '../l10n/app_localizations.dart';
import '../network/app_exception.dart';
import '../reservations/reservation_models.dart';
import 'async_view.dart';
import 'states.dart';

/// How many pages [total] items make at [pageSize] per page (at least one, so "1 / 1" for an empty list).
int pageCount(int total, int pageSize) =>
    total <= 0 ? 1 : (total + pageSize - 1) ~/ pageSize;

/// The page to show when [page] is past the end (the last item of the last page was handled or removed):
/// the last page that still exists, never below 1.
int clampPage(int page, int total, int pageSize) {
  final last = pageCount(total, pageSize);
  return page < 1 ? 1 : (page > last ? last : page);
}

/// Whether there is more to load after [loaded] of [total] items.
bool hasMore(int loaded, int total) => loaded < total;

/// A list that loads its first page, then the next ones on "Load more", keeping what it already has.
/// Give it a new [key] when a filter changes: it starts again from page 1 with the new filter.
class LoadMoreList<T> extends StatefulWidget {
  const LoadMoreList({
    super.key,
    required this.load,
    required this.itemBuilder,
    this.pageSize = 20,
    this.emptyMessage,
    this.skeleton = const ListSkeleton(),
    this.padding = const EdgeInsets.all(16),
    this.spacing = 12,
    this.refreshEvery,
  });

  /// Reloads the first page this often while only the first page is shown (an inbox picks up new messages);
  /// once more pages are loaded it waits, so the reader does not lose their place.
  final Duration? refreshEvery;

  /// Loads one page (1-based) of [pageSize] items.
  final Future<Paged<T>> Function(int page, int pageSize) load;
  final Widget Function(BuildContext context, T item, VoidCallback reload)
  itemBuilder;
  final int pageSize;
  final String? emptyMessage;
  final Widget skeleton;
  final EdgeInsets padding;
  final double spacing;

  @override
  State<LoadMoreList<T>> createState() => _LoadMoreListState<T>();
}

class _LoadMoreListState<T> extends State<LoadMoreList<T>> {
  final _items = <T>[];
  int _total = 0;
  int _page = 0;
  bool _loading = false;
  bool _started = false;
  int _generation = 0;
  Object? _error;

  Timer? _timer;

  @override
  void initState() {
    super.initState();
    _reload();
    final every = widget.refreshEvery;
    if (every != null) {
      _timer = Timer.periodic(every, (_) {
        if (_page <= 1 && !_loading) _reload();
      });
    }
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  /// From the first page again (pull to refresh, or after an action changed the data).
  Future<void> _reload() async {
    // A reload while a page is still on its way must not be swallowed, and that late answer must not land in the
    // fresh list (it would be page 2 shown as page 1): every reload starts a new generation, older answers are dropped.
    _generation++;
    _page = 0;
    _items.clear();
    _total = 0;
    _started = false;
    _loading = false;
    await _next();
  }

  Future<void> _next() async {
    if (_loading) return;
    final generation = _generation;
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final page = await widget.load(_page + 1, widget.pageSize);
      if (!mounted || generation != _generation) return;
      setState(() {
        _page++;
        _items.addAll(page.items);
        _total = page.totalCount;
      });
    } on Object catch (e) {
      if (mounted && generation == _generation) setState(() => _error = e);
    } finally {
      if (mounted && generation == _generation) {
        setState(() {
          _loading = false;
          _started = true;
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    if (!_started && _loading) return widget.skeleton;
    if (_items.isEmpty && _error != null) {
      final e = _error;
      return ErrorView(
        message: e is AppException ? e.message : t.genericError,
        retryLabel: t.retry,
        onRetry: _reload,
      );
    }
    if (_items.isEmpty) {
      return RefreshIndicator(
        onRefresh: _reload,
        child: ListView(
          children: [EmptyState(message: widget.emptyMessage ?? t.noData)],
        ),
      );
    }
    final more = hasMore(_items.length, _total);
    return RefreshIndicator(
      onRefresh: _reload,
      child: ListView.separated(
        padding: widget.padding,
        itemCount: _items.length + 1,
        separatorBuilder: (_, _) => SizedBox(height: widget.spacing),
        itemBuilder: (context, i) {
          if (i < _items.length) {
            return widget.itemBuilder(context, _items[i], _reload);
          }
          // The footer: how many are shown, and the button for the next page while there is one.
          return Column(
            children: [
              Text(
                t.shownOfTotal(_items.length, _total),
                key: const Key('shown_of_total'),
                style: TextStyle(
                  color: Theme.of(context).colorScheme.outline,
                  fontSize: 12,
                ),
              ),
              if (_error != null)
                Padding(
                  padding: const EdgeInsets.only(top: 4),
                  child: Text(
                    _error is AppException
                        ? (_error as AppException).message
                        : t.genericError,
                    style: TextStyle(
                      color: Theme.of(context).colorScheme.error,
                    ),
                  ),
                ),
              if (more)
                Padding(
                  padding: const EdgeInsets.only(top: 8),
                  child: OutlinedButton(
                    key: const Key('load_more'),
                    onPressed: _loading ? null : _next,
                    child: _loading
                        ? const SizedBox(
                            width: 18,
                            height: 18,
                            child: CircularProgressIndicator(strokeWidth: 2),
                          )
                        : Text(t.loadMore),
                  ),
                ),
            ],
          );
        },
      ),
    );
  }
}

/// Desktop: "total · page / pages" with previous and next buttons, for tables that show one page at a time.
class PageBar extends StatelessWidget {
  const PageBar({
    super.key,
    required this.page,
    required this.pageSize,
    required this.total,
    required this.onPage,
    this.keyPrefix = 'page',
  });

  final int page;
  final int pageSize;
  final int total;
  final ValueChanged<int> onPage;

  /// Keys of the buttons: `<prefix>_prev` and `<prefix>_next`.
  final String keyPrefix;

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context);
    final pages = pageCount(total, pageSize);
    return Row(
      mainAxisAlignment: MainAxisAlignment.end,
      children: [
        Text('$total  ·  $page / $pages', key: Key('${keyPrefix}_info')),
        IconButton(
          key: Key('${keyPrefix}_prev'),
          tooltip: t.previousPage,
          onPressed: page > 1 ? () => onPage(page - 1) : null,
          icon: const Icon(Icons.chevron_left),
        ),
        IconButton(
          key: Key('${keyPrefix}_next'),
          tooltip: t.nextPage,
          onPressed: page < pages ? () => onPage(page + 1) : null,
          icon: const Icon(Icons.chevron_right),
        ),
      ],
    );
  }
}
