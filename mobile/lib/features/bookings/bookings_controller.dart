import 'dart:async';

import 'package:flutter/widgets.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/api_client.dart';
import '../../core/models.dart';
import '../auth/auth_controller.dart';

/// The signed in driver's open rides. Checks for new ones while the app is on screen.
class BookingsController extends AsyncNotifier<List<Booking>> {
  static const interval = Duration(seconds: 20);

  ApiClient get _api => ref.read(apiClientProvider);

  @override
  Future<List<Booking>> build() async {
    // Start again for each user, so one driver never sees another's rides.
    final user = ref.watch(currentUserProvider.select((u) => (u?.id, u?.isAdmin)));
    if (user.$1 == null || user.$2 == true) return const [];
    final timer = Timer.periodic(interval, (_) {
      if (WidgetsBinding.instance.lifecycleState case null || AppLifecycleState.resumed) refresh();
    });
    final lifecycle = AppLifecycleListener(onResume: refresh);
    ref.onDispose(() {
      timer.cancel();
      lifecycle.dispose();
    });
    return _load();
  }

  Future<List<Booking>> _load() async {
    final res = await _api.call(
      (d) => d.get<Map<String, dynamic>>('/bookings', queryParameters: {'open': true, 'pageSize': 100}),
    );
    return Paged.fromJson(res.data!, Booking.fromJson).items;
  }

  /// Keeps the rides already on screen when the server cannot be reached.
  Future<void> refresh() async {
    try {
      final list = await _load();
      if (ref.mounted) state = AsyncData(list);
    } on ApiException catch (e, st) {
      if (ref.mounted && !state.hasValue) state = AsyncError(e, st);
    }
  }

  Future<void> accept(Booking b) => _act(b, 'accept');
  Future<void> finish(Booking b) => _act(b, 'finish');

  Future<void> _act(Booking b, String action) async {
    try {
      await _api.call((d) => d.post<Map<String, dynamic>>('/bookings/${b.id}/$action'));
    } finally {
      await refresh(); // also after a refusal: dispatch may have moved or cancelled the ride
    }
  }
}

final bookingsProvider = AsyncNotifierProvider<BookingsController, List<Booking>>(BookingsController.new);
