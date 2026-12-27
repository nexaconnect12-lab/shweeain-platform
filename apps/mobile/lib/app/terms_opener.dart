import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/api/terms_gate.dart';
import '../core/routing/app_routes.dart';
import 'router.dart';

/// Shows the terms of use on top of whatever page the member is on.
final termsOpenerProvider = Provider<void>((ref) {
  final router = ref.watch(routerProvider);
  ref.watch(termsGateProvider).open = () => unawaited(router.push<void>(AppRoutes.terms));
});
