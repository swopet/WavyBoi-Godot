// Ported from the Godot 3 sketch in D:/Wavy (FoldingReflectionsShader.tres): the disc's noise
// pattern, sampled through the same pleat folding as the mesh. Added: detail and tint.
shader_type spatial;
render_mode cull_disabled;

uniform vec2 resolution;
uniform float radius;
uniform float reflections;
uniform float fold_angle;
uniform float fold_angle_variance;
uniform float time_mod;
uniform float detail = 15.0;
uniform vec4 tint : source_color = vec4(1.0);
const float pi = 3.1415926535;

mat4 rotation3d(vec3 axis, float angle) {
  axis = normalize(axis);
  float s = sin(angle);
  float c = cos(angle);
  float oc = 1.0 - c;
  return mat4(
		vec4(oc * axis.x * axis.x + c,           oc * axis.x * axis.y - axis.z * s,  oc * axis.z * axis.x + axis.y * s,  0.0),
    vec4(oc * axis.x * axis.y + axis.z * s,  oc * axis.y * axis.y + c,           oc * axis.y * axis.z - axis.x * s,  0.0),
    vec4(oc * axis.z * axis.x - axis.y * s,  oc * axis.y * axis.z + axis.x * s,  oc * axis.z * axis.z + c,           0.0),
		vec4(0.0,                                0.0,                                0.0,                                1.0)
	);
}

vec2 cis(float angle) {
	return vec2(cos(angle),sin(angle));
}

//	Simplex 4D Noise 
//	by Ian McEwan, Ashima Arts
//
vec4 permute(vec4 x){return mod(((x*34.0)+1.0)*x, 289.0);}
float permute_float(float x){return floor(mod(((x*34.0)+1.0)*x, 289.0));}
vec4 taylorInvSqrt(vec4 r){return 1.79284291400159 - 0.85373472095314 * r;}
float taylorInvSqrt_float(float r){return 1.79284291400159 - 0.85373472095314 * r;}

vec4 grad4(float j, vec4 ip){
  const vec4 ones = vec4(1.0, 1.0, 1.0, -1.0);
  vec4 p,s;

  p.xyz = floor( fract (vec3(j) * ip.xyz) * 7.0) * ip.z - 1.0;
  p.w = 1.5 - dot(abs(p.xyz), ones.xyz);
  s = vec4(1.0) - step(vec4(0.0), p); // 1 where p < 0
  p.xyz = p.xyz + (s.xyz*2.0 - 1.0) * s.www; 

  return p;
}

float snoise(vec4 v){
  const vec2  C = vec2( 0.138196601125010504,  // (5 - sqrt(5))/20  G4
                        0.309016994374947451); // (sqrt(5) - 1)/4   F4
// First corner
  vec4 i  = floor(v + dot(v, C.yyyy) );
  vec4 x0 = v -   i + dot(i, C.xxxx);

// Other corners

// Rank sorting originally contributed by Bill Licea-Kane, AMD (formerly ATI)
  vec4 i0;

  vec3 isX = step( x0.yzw, x0.xxx );
  vec3 isYZ = step( x0.zww, x0.yyz );
//  i0.x = dot( isX, vec3( 1.0 ) );
  i0.x = isX.x + isX.y + isX.z;
  i0.yzw = 1.0 - isX;

//  i0.y += dot( isYZ.xy, vec2( 1.0 ) );
  i0.y += isYZ.x + isYZ.y;
  i0.zw += 1.0 - isYZ.xy;

  i0.z += isYZ.z;
  i0.w += 1.0 - isYZ.z;

  // i0 now contains the unique values 0,1,2,3 in each channel
  vec4 i3 = clamp( i0, 0.0, 1.0 );
  vec4 i2 = clamp( i0-1.0, 0.0, 1.0 );
  vec4 i1 = clamp( i0-2.0, 0.0, 1.0 );

  //  x0 = x0 - 0.0 + 0.0 * C 
  vec4 x1 = x0 - i1 + 1.0 * C.xxxx;
  vec4 x2 = x0 - i2 + 2.0 * C.xxxx;
  vec4 x3 = x0 - i3 + 3.0 * C.xxxx;
  vec4 x4 = x0 - 1.0 + 4.0 * C.xxxx;

// Permutations
  i = mod(i, 289.0); 
  float j0 = permute_float( permute_float( permute_float( permute_float(i.w) + i.z) + i.y) + i.x);
  vec4 j1 = permute( permute( permute( permute (
             i.w + vec4(i1.w, i2.w, i3.w, 1.0 ))
           + i.z + vec4(i1.z, i2.z, i3.z, 1.0 ))
           + i.y + vec4(i1.y, i2.y, i3.y, 1.0 ))
           + i.x + vec4(i1.x, i2.x, i3.x, 1.0 ));
// Gradients
// ( 7*7*6 points uniformly over a cube, mapped onto a 4-octahedron.)
// 7*7*6 = 294, which is close to the ring size 17*17 = 289.

  vec4 ip = vec4(1.0/294.0, 1.0/49.0, 1.0/7.0, 0.0) ;

  vec4 p0 = grad4(j0,   ip);
  vec4 p1 = grad4(j1.x, ip);
  vec4 p2 = grad4(j1.y, ip);
  vec4 p3 = grad4(j1.z, ip);
  vec4 p4 = grad4(j1.w, ip);

// Normalise gradients
  vec4 norm = taylorInvSqrt(vec4(dot(p0,p0), dot(p1,p1), dot(p2, p2), dot(p3,p3)));
  p0 *= norm.x;
  p1 *= norm.y;
  p2 *= norm.z;
  p3 *= norm.w;
  p4 *= taylorInvSqrt_float(dot(p4,p4));

// Mix contributions from the five corners
  vec3 m0 = max(0.6 - vec3(dot(x0,x0), dot(x1,x1), dot(x2,x2)), 0.0);
  vec2 m1 = max(0.6 - vec2(dot(x3,x3), dot(x4,x4)            ), 0.0);
  m0 = m0 * m0;
  m1 = m1 * m1;
  return 49.0 * ( dot(m0*m0, vec3( dot( p0, x0 ), dot( p1, x1 ), dot( p2, x2 )))
               + dot(m1*m1, vec2( dot( p3, x3 ), dot( p4, x4 ) ) ) ) ;

}

float get_d(vec2 p) {
	float angle = atan(p.y,p.x);
	float region = floor(angle * reflections / pi);
	float theta_0;
	float theta_1;
	float theta_2;
	if (mod(region,2.0) == 0.0) {
		theta_0 = region * pi / reflections;
		theta_1 = (region + 1.0) * pi / reflections;
		theta_2 = (region + 2.0) * pi / reflections;
	}
	else {
		theta_0 = (region + 1.0) * pi / reflections;
		theta_1 = (region) * pi / reflections;
		theta_2 = (region - 1.0) * pi / reflections;
	}
	vec2 a0 = cis(theta_0);
	vec2 a1 = cis(theta_1);
	vec2 a2 = cis(theta_2);
	//b is now p expressed in the basis of a0 and a1
	vec2 b = inverse(mat2(a0,a1)) * p;
	//now need to determine the 3d equivalents of a0 and a1
	vec3 c0 = (rotation3d(vec3(sin(theta_0),0,-cos(theta_0)),fold_angle + fold_angle_variance*cos(theta_0+time_mod))*vec4(a0.x,0.0,a0.y,0.0)).xyz;
	vec3 c2 = (rotation3d(vec3(sin(theta_2),0,-cos(theta_2)),fold_angle + fold_angle_variance*cos(theta_2+time_mod))*vec4(a2.x,0.0,a2.y,0.0)).xyz;
	float alpha = pi / reflections;
	float beta = asin(length(cross(c2,c0)) / (length(c2) * length(c0))) / 2.0;
	float theta = acos(cos(alpha)/cos(beta));
	vec3 c1_axis = (c2 - c0);
	if (mod(region,2.0) == 0.0) c1_axis = -c1_axis;
	vec3 c1 = (rotation3d(c1_axis,-theta) * vec4(normalize(c0 + c2),0.0)).xyz;
	vec3 p_3d = b.x * c0 + b.y * c1;
	p_3d = p_3d - vec3(0.1,0.0,0.0);
	p_3d = (rotation3d(vec3(0.0,0.0,1.0),time_mod)*vec4(p_3d,0.0)).xyz;
	float noise = snoise(vec4(p_3d * detail,0.0 + 1.0 * sin(time_mod))) * 0.6 + snoise(vec4(p_3d * detail * 2.0,2.0)) * 0.3  + snoise(vec4(p_3d * detail * 4.0,4.0)) * 0.1;
	float divs = 1.0/12.0;
	vec3 d_3d = mod(p_3d,divs)*2.0/divs;
	d_3d = min(d_3d,vec3(2.0)-d_3d);
	float d = min(d_3d.x,(min(d_3d.y,d_3d.z)))*(0.5 + 0.5 * cos(time_mod)) + (0.5 + 0.5 * sin(time_mod))*noise;
	
	return noise;
}

void fragment() {
	vec2 p = 2.0*(UV - vec2(0.5,0.5));
	float d = get_d(p) * 0.6
		+ 0.1 * get_d(p+vec2(0.5,0.0)/resolution)
		+ 0.1 * get_d(p+vec2(-0.5,0.0)/resolution)
		+ 0.1 * get_d(p+vec2(0.0,0.5)/resolution)
		+ 0.1 * get_d(p+vec2(0.0,-0.5)/resolution);
	ALBEDO = clamp(vec3(d), 0.0, 1.0) * tint.rgb;
	// Godot 4 lights a surface with more sky reflection than Godot 3 did, which greyed the gaps
	SPECULAR = 0.0;
}
