// A flat picture turned in 3D: the card leans towards the mouse.
// Perspective math after the CC0 "2D Perspective" shader by Hei (godotshaders.com).
shader_type canvas_item;

uniform float fov : hint_range(1.0, 179.0) = 40.0;
uniform float y_rot : hint_range(-60.0, 60.0) = 0.0;
uniform float x_rot : hint_range(-60.0, 60.0) = 0.0;
// A light sheen that moves with the tilt.
uniform float sheen : hint_range(0.0, 1.0) = 0.18;

varying flat vec2 offset;
varying vec3 point;

void vertex() {
	float sin_b = sin(radians(y_rot));
	float cos_b = cos(radians(y_rot));
	float sin_c = sin(radians(x_rot));
	float cos_c = cos(radians(x_rot));

	mat3 inverse_rotation;
	inverse_rotation[0][0] = cos_b;
	inverse_rotation[0][1] = 0.0;
	inverse_rotation[0][2] = -sin_b;
	inverse_rotation[1][0] = sin_b * sin_c;
	inverse_rotation[1][1] = cos_c;
	inverse_rotation[1][2] = cos_b * sin_c;
	inverse_rotation[2][0] = sin_b * cos_c;
	inverse_rotation[2][1] = -sin_c;
	inverse_rotation[2][2] = cos_b * cos_c;

	float t = tan(radians(fov) / 2.0);
	point = inverse_rotation * vec3(UV - 0.5, 0.5 / t);
	float v = (0.5 / t) + 0.5;
	point.xy *= v * inverse_rotation[2].z;
	offset = v * inverse_rotation[2].xy;

	// Room around the picture for its corners when it leans.
	VERTEX += (UV - 0.5) / TEXTURE_PIXEL_SIZE * t;
}

void fragment() {
	if (point.z <= 0.0) discard;
	vec2 uv = (point.xy / point.z).xy - offset;
	vec4 color = texture(TEXTURE, uv + 0.5);
	color.a *= step(max(abs(uv.x), abs(uv.y)), 0.5);
	float band = 1.0 - abs((uv.x + uv.y) - (y_rot - x_rot) / 60.0) * 2.0;
	color.rgb += clamp(band, 0.0, 1.0) * sheen * color.a;
	COLOR = color;
}
