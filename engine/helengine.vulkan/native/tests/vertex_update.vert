#version 450
layout(location=0) in vec3 Position;
layout(location=1) in vec3 Normal;
layout(location=2) in vec2 Uv;
layout(set=0,binding=0) uniform TestMode { vec4 Mode; } Test;
layout(location=0) out vec4 Attributes;
void main() {
    gl_Position=vec4(Position,1.0);
    Attributes=Test.Mode.x<0.5?vec4(Normal*0.5+0.5,1.0):vec4(Uv,0.0,1.0);
}
