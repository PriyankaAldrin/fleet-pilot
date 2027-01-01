import 'package:fleet_pilot/core/models.dart';
import 'package:fleet_pilot/features/auth/auth_controller.dart';
import 'package:fleet_pilot/features/bookings/booking_widgets.dart';
import 'package:fleet_pilot/features/bookings/bookings_controller.dart';
import 'package:fleet_pilot/features/common/settings_screen.dart';
import 'package:fleet_pilot/features/driver/driver_shift_controller.dart';
import 'package:fleet_pilot/features/odometer/capture_odometer_screen.dart';
import 'package:fleet_pilot/l10n/app_localizations.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shared_preferences/shared_preferences.dart';

Booking _ride(int id, String status) => Booking.fromJson({
      'id': id,
      'reference': 'BK$id',
      'driverName': 'Omar',
      'pickupTime': '2027-01-02T05:00:00Z',
      'pickupLocation': 'DXB Terminal 3',
      'passengers': 2,
      'status': status,
    });

class _FakeRides extends BookingsController {
  @override
  Future<List<Booking>> build() async => [_ride(1, 'Assigned')];

  @override
  Future<void> accept(Booking b) async => state = AsyncData([_ride(1, 'Accepted')]);
  @override
  Future<void> finish(Booking b) async => state = const AsyncData([]);

  void receive() => state = AsyncData([...state.value!, _ride(2, 'Assigned')]);
}

class _FakeAuth extends AuthController {
  bool signedOut = false;

  @override
  AuthState build() =>
      SignedIn(AppUser(id: 2, name: 'Omar', email: 'omar@x.io', role: UserRole.driver, isActive: true));

  @override
  Future<void> signOut() async => signedOut = true;
}

class _FakeShift extends DriverShiftController {
  _FakeShift(this._current);
  final CurrentShift? _current;

  @override
  Future<DriverShiftState> build() async => DriverShiftState(current: _current, checked: true);
  @override
  Future<void> refresh() async {}
}

Widget _app(Widget home) => MaterialApp(
      supportedLocales: AppLocalizations.supportedLocales,
      localizationsDelegates: const [AppLocalizations.delegate, ...GlobalMaterialLocalizations.delegates],
      home: home,
    );

void main() {
  testWidgets('driver accepts, finishes and is told about a new ride', (tester) async {
    final rides = _FakeRides();
    await tester.pumpWidget(ProviderScope(
      overrides: [bookingsProvider.overrideWith(() => rides)],
      child: _app(const Scaffold(body: SingleChildScrollView(child: DriverRides()))),
    ));
    await tester.pumpAndSettle();
    expect(find.text('DXB Terminal 3'), findsOneWidget);

    await tester.tap(find.text('Accept ride'));
    await tester.pumpAndSettle();
    expect(find.text('Accept ride'), findsNothing);

    rides.receive();
    await tester.pumpAndSettle();
    expect(find.text('You have a new ride'), findsOneWidget);

    await tester.tap(find.text('Finish ride'));
    await tester.pumpAndSettle();
    await tester.tap(find.widgetWithText(FilledButton, 'Finish ride').last);
    await tester.pumpAndSettle();
    expect(find.text('No rides right now'), findsOneWidget);
  });

  for (final onShift in [true, false]) {
    testWidgets('sign out ${onShift ? 'asks for the odometer first' : 'is direct when not on shift'}', (tester) async {
      SharedPreferences.setMockInitialValues({});
      final auth = _FakeAuth();
      final shift = CurrentShift(
        clientId: 'c',
        serverId: 1,
        vehicleId: 1,
        vehiclePlate: 'D 1',
        vehicleDescription: 'BMW',
        startTime: DateTime(2027),
        startKm: 100,
      );
      await tester.pumpWidget(ProviderScope(
        overrides: [
          authControllerProvider.overrideWith(() => auth),
          driverShiftProvider.overrideWith(() => _FakeShift(onShift ? shift : null)),
        ],
        child: _app(const SettingsScreen()),
      ));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Sign out'));
      await tester.pump();
      await tester.pump(const Duration(seconds: 1));
      expect(find.byType(CaptureOdometerScreen), onShift ? findsOneWidget : findsNothing);
      expect(auth.signedOut, !onShift);
    });
  }
}
