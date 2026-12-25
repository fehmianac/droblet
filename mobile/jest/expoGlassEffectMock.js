/* global jest */
// expo-glass-effect in Jest: GlassView / GlassContainer are plain Views that keep their glass props (glassEffectStyle,
// tintColor, isInteractive…) visible to tests. They are components of their own, not View itself: GlassSurface
// registers GlassView with NativeWind, and that must not re-register the core View.
const React = require('react');
const { View } = require('react-native');

function GlassView(props) {
  return React.createElement(View, props);
}
function GlassContainer(props) {
  return React.createElement(View, props);
}

module.exports = {
  GlassView,
  GlassContainer,
  isLiquidGlassAvailable: jest.fn(() => false),
  isGlassEffectAPIAvailable: jest.fn(() => false),
};
