/*
 * HOME com fim de curso por eixo
 * Baseado no diagnÃ³stico de direÃ§Ãµes com escape em espiral
 */

#include <Servo.h>

const uint8_t PIN_STEP_X = 2;
const uint8_t PIN_STEP_Y = 3;
const uint8_t PIN_DIR_X  = 5;
const uint8_t PIN_DIR_Y  = 6;
const uint8_t PIN_ENABLE = 8;
const uint8_t PIN_LIM_X  = 9;
const uint8_t PIN_LIM_Y  = 10;
const uint8_t PIN_SERVO_Z = 11; // sinal no conector Z+ da CNC Shield V3

const float    STEPS_PER_MM = 200.0;

const uint16_t SPEED_NORMAL = 800;
const uint16_t SPEED_XY = 1200;
const uint16_t SPEED_HOME_XY_FAST = 800;
const uint16_t SPEED_HOME_XY_SLOW = 1200;
const int SERVO_Z_MIN_ANGLE = 45;
const int SERVO_Z_MAX_ANGLE = 135;
const int SERVO_Z_HOME_ANGLE = 90;
const int SERVO_Z_STEP_DEGREES = 5;
const int SERVO_Z_UP_DIRECTION = -1; // use +1 if ZU moves the mechanism down

const float HOME_MAX_MM = 300.0;
const float HOME_BACKOFF_MM = 5.0;
const float HOME_SLOW_APPROACH_MM = 30.0;
const uint8_t ESCAPE_MAX = 10;
const uint8_t LIMIT_CONFIRM_SAMPLES = 8;
const uint8_t HOME_LIMIT_CONFIRM_SAMPLES = 20;
const uint16_t LIMIT_CHECK_INTERVAL_STEPS = 50;

// Ajuste conforme seu robÃ´
const uint8_t HOME_DIR_X = LOW;   // X esquerda
const uint8_t HOME_DIR_Y = LOW;   // Y home
Servo servoZ;
int servoZAngle = SERVO_Z_HOME_ANGLE;

void moveServoZTo(int targetAngle) {
  targetAngle = constrain(targetAngle, SERVO_Z_MIN_ANGLE, SERVO_Z_MAX_ANGLE);
  int travelDegrees = abs(targetAngle - servoZAngle);
  servoZAngle = targetAngle;
  servoZ.write(servoZAngle);
  delay((unsigned long)travelDegrees * 15 + 50);

  Serial.print(F("  Servo Z em "));
  Serial.print(servoZAngle);
  Serial.println(F(" graus."));
}

void enableMotors() {
  digitalWrite(PIN_ENABLE, LOW);
  delay(10);
}

void disableMotors() {
  delay(100);
  digitalWrite(PIN_ENABLE, HIGH);
}

bool sensorTriggered(uint8_t pin) {
  bool a = (digitalRead(pin) == HIGH);
  delay(1);
  bool b = (digitalRead(pin) == HIGH);
  delay(1);
  bool c = (digitalRead(pin) == HIGH);
  return (a && b && c);
}


bool limitTriggeredDuringMove(uint8_t pin) {
  uint8_t highCount = 0;

  for (uint8_t i = 0; i < LIMIT_CONFIRM_SAMPLES; i++) {
    if (digitalRead(pin) == HIGH) {
      highCount++;
    }
    delayMicroseconds(200);
  }

  return highCount >= LIMIT_CONFIRM_SAMPLES;
}

bool homeLimitTriggered(uint8_t pin) {
  uint8_t highCount = 0;

  for (uint8_t i = 0; i < HOME_LIMIT_CONFIRM_SAMPLES; i++) {
    if (digitalRead(pin) == HIGH) {
      highCount++;
    }
    delayMicroseconds(300);
  }

  return highCount >= HOME_LIMIT_CONFIRM_SAMPLES;
}
uint8_t oppositeDir(uint8_t dir) {
  return dir == HIGH ? LOW : HIGH;
}

void stepMotor(uint8_t stepPin, uint16_t speedDelay) {
  digitalWrite(stepPin, HIGH);
  delayMicroseconds(2);
  digitalWrite(stepPin, LOW);
  delayMicroseconds(speedDelay);
}

void moveRawSpeed(uint8_t stepPin, uint8_t dirPin, uint8_t dir, float mm, uint16_t speedDelay) {
  digitalWrite(dirPin, dir);
  delay(5);

  long steps = (long)(mm * STEPS_PER_MM);

  for (long i = 0; i < steps; i++) {
    stepMotor(stepPin, speedDelay);
  }

  delay(50);
}

void moveRaw(uint8_t stepPin, uint8_t dirPin, uint8_t dir, float mm) {
  moveRawSpeed(stepPin, dirPin, dir, mm, SPEED_NORMAL);
}

bool escapeLimitSwitch(uint8_t stepPin, uint8_t dirPin, uint8_t limPin, uint8_t dirDesejada) {
  if (!sensorTriggered(limPin)) return true;

  Serial.println(F("  Fim de curso ativo â€” iniciando escape em espiral..."));

  uint8_t dirOposta = oppositeDir(dirDesejada);

  for (uint8_t i = 1; i <= ESCAPE_MAX; i++) {
    Serial.print(F("  Escape tentativa "));
    Serial.print(i);
    Serial.print(F(": "));
    Serial.print(i);
    Serial.println(F("mm direcao desejada"));

    moveRaw(stepPin, dirPin, dirDesejada, i);

    if (!sensorTriggered(limPin)) {
      Serial.println(F("  Sensor desacionado."));
      return true;
    }

    uint8_t mmOposto = i + 1;

    Serial.print(F("  Escape tentativa "));
    Serial.print(i);
    Serial.print(F(": "));
    Serial.print(mmOposto);
    Serial.println(F("mm direcao oposta"));

    moveRaw(stepPin, dirPin, dirOposta, mmOposto);

    if (!sensorTriggered(limPin)) {
      Serial.println(F("  Sensor desacionado."));
      return true;
    }
  }

  Serial.println(F("  ERRO: nao conseguiu escapar do fim de curso."));
  return false;
}

bool moveUntilLimit(uint8_t stepPin, uint8_t dirPin, uint8_t limPin,
                    uint8_t dir, float maxMm, uint16_t speedDelay,
                    float minTriggerMm = 0.0) {
  digitalWrite(dirPin, dir);
  delay(5);

  long maxSteps = (long)(maxMm * STEPS_PER_MM);
  long minTriggerSteps = (long)(minTriggerMm * STEPS_PER_MM);

  if (minTriggerSteps > 0) {
    Serial.print(F("  Distancia minima antes do sensor: "));
    Serial.print(minTriggerMm);
    Serial.println(F("mm."));
  }

  for (long i = 0; i < maxSteps; i++) {
    if (digitalRead(limPin) == HIGH && homeLimitTriggered(limPin)) {
      if (i < minTriggerSteps) {
        Serial.println(F("  ERRO: fim de curso acionou antes da distancia minima."));
        return false;
      }

      Serial.println(F("  Fim de curso encontrado."));
      return true;
    }

    stepMotor(stepPin, speedDelay);
  }

  Serial.println(F("  ERRO: nao encontrou o fim de curso dentro do limite."));
  return false;
}
bool homeAxis(const char* axisName,
              uint8_t stepPin,
              uint8_t dirPin,
              uint8_t limPin,
              uint8_t homeDir,
              uint16_t fastSpeed,
              uint16_t slowSpeed,
              float minTriggerMm = 0.0) {
  Serial.print(F("=== HOME "));
  Serial.print(axisName);
  Serial.println(F(" ==="));

  enableMotors();

  bool sensorAtStart = sensorTriggered(limPin);

  if (sensorAtStart) {
    Serial.println(F("  Sensor ja esta acionado. Tentando liberar antes do home..."));

    if (!escapeLimitSwitch(stepPin, dirPin, limPin, oppositeDir(homeDir))) {
      disableMotors();
      return false;
    }
  }

  float effectiveMinTriggerMm = sensorAtStart ? 0.0 : minTriggerMm;

  Serial.println(F("  Indo rapido ate o fim de curso..."));

  if (!moveUntilLimit(stepPin, dirPin, limPin, homeDir, HOME_MAX_MM, fastSpeed, effectiveMinTriggerMm)) {
    disableMotors();
    return false;
  }

  Serial.println(F("  Recuando para liberar sensor..."));
  moveRawSpeed(stepPin, dirPin, oppositeDir(homeDir), HOME_BACKOFF_MM, fastSpeed);

  if (sensorTriggered(limPin)) {
    Serial.println(F("  ERRO: sensor continuou acionado depois do recuo."));
    disableMotors();
    return false;
  }

  Serial.println(F("  Aproximacao lenta..."));

  if (!moveUntilLimit(stepPin, dirPin, limPin, homeDir, HOME_SLOW_APPROACH_MM, slowSpeed)) {
    disableMotors();
    return false;
  }

  Serial.println(F("  Recuo final pequeno..."));
  moveRawSpeed(stepPin, dirPin, oppositeDir(homeDir), 2.0, slowSpeed);

  Serial.print(F("  HOME "));
  Serial.print(axisName);
  Serial.println(F(" concluido. Posicao = 0"));

  disableMotors();
  return true;
}

bool moveStepsMM(uint8_t stepPin, uint8_t dirPin, uint8_t limPin,
                 uint8_t dir, uint8_t homeDir, float mm) {
  enableMotors();

  if (!escapeLimitSwitch(stepPin, dirPin, limPin, dir)) {
    disableMotors();
    return false;
  }

  digitalWrite(dirPin, dir);
  delay(5);

  long steps = (long)(mm * STEPS_PER_MM);
  bool checkLimit = (dir == homeDir);

  for (long i = 0; i < steps; i++) {
    if (checkLimit && sensorTriggered(limPin)) {
      Serial.println(F("  Fim de curso atingido!"));
      disableMotors();
      return false;
    }

    stepMotor(stepPin, SPEED_NORMAL);
  }

  disableMotors();
  return true;
}
bool moveXYMM(float dxMm, float dyMm) {
  float absX = fabs(dxMm);
  float absY = fabs(dyMm);

  long stepsX = (long)(absX * STEPS_PER_MM);
  long stepsY = (long)(absY * STEPS_PER_MM);

  if (stepsX <= 0 && stepsY <= 0) return true;

  uint8_t dirX = dxMm >= 0 ? oppositeDir(HOME_DIR_X) : HOME_DIR_X;
  uint8_t dirY = dyMm >= 0 ? oppositeDir(HOME_DIR_Y) : HOME_DIR_Y;
  bool checkLimitX = (stepsX > 0 && dirX == HOME_DIR_X);
  bool checkLimitY = (stepsY > 0 && dirY == HOME_DIR_Y);

  enableMotors();

  if (stepsX > 0 && sensorTriggered(PIN_LIM_X)) {
    Serial.println(F("  Sensor X ativo antes do XY. Execute HX/HOME ou libere o fim de curso."));
    disableMotors();
    return false;
  }

  if (stepsY > 0 && sensorTriggered(PIN_LIM_Y)) {
    Serial.println(F("  Sensor Y ativo antes do XY. Execute HY/HOME ou libere o fim de curso."));
    disableMotors();
    return false;
  }

  if (stepsX > 0) digitalWrite(PIN_DIR_X, dirX);
  if (stepsY > 0) digitalWrite(PIN_DIR_Y, dirY);
  delay(5);

  long majorSteps = max(stepsX, stepsY);
  long accX = 0;
  long accY = 0;

  for (long i = 0; i < majorSteps; i++) {
    bool stepXNow = false;
    bool stepYNow = false;

    if (stepsX > 0) {
      accX += stepsX;
      if (accX >= majorSteps) {
        accX -= majorSteps;
        stepXNow = true;
      }
    }

    if (stepsY > 0) {
      accY += stepsY;
      if (accY >= majorSteps) {
        accY -= majorSteps;
        stepYNow = true;
      }
    }

    if (stepXNow) digitalWrite(PIN_STEP_X, HIGH);
    if (stepYNow) digitalWrite(PIN_STEP_Y, HIGH);
    delayMicroseconds(2);
    if (stepXNow) digitalWrite(PIN_STEP_X, LOW);
    if (stepYNow) digitalWrite(PIN_STEP_Y, LOW);
    delayMicroseconds(SPEED_XY);

    if ((i % LIMIT_CHECK_INTERVAL_STEPS) == 0) {
      if (checkLimitX && limitTriggeredDuringMove(PIN_LIM_X)) {
        Serial.println(F("  Fim de curso X atingido!"));
        disableMotors();
        return false;
      }

      if (checkLimitY && limitTriggeredDuringMove(PIN_LIM_Y)) {
        Serial.println(F("  Fim de curso Y atingido!"));
        disableMotors();
        return false;
      }
    }
  }

  disableMotors();
  return true;
}
void printSensors() {
  Serial.print(F("X(D9)="));
  Serial.print(sensorTriggered(PIN_LIM_X) ? "ACIONADO" : "livre");

  Serial.print(F("  Y(D10)="));
  Serial.print(sensorTriggered(PIN_LIM_Y) ? "ACIONADO" : "livre");
  Serial.print(F("  Z(servo)="));
  Serial.print(servoZAngle);
  Serial.println(F(" graus"));
}

void setup() {
  Serial.begin(115200);

  pinMode(PIN_STEP_X, OUTPUT);
  pinMode(PIN_STEP_Y, OUTPUT);

  pinMode(PIN_DIR_X, OUTPUT);
  pinMode(PIN_DIR_Y, OUTPUT);

  pinMode(PIN_ENABLE, OUTPUT);

  pinMode(PIN_LIM_X, INPUT);
  pinMode(PIN_LIM_Y, INPUT);

  servoZ.attach(PIN_SERVO_Z);
  servoZ.write(servoZAngle);

  digitalWrite(PIN_ENABLE, HIGH);

  Serial.println(F("=== CONTROLE COM HOME ==="));
  Serial.println(F("Comandos:"));
  Serial.println(F("  XR5 / XL5"));
  Serial.println(F("  YF5 / YB5"));
  Serial.println(F("  XY10,15 = X e Y simultaneos (relativo)"));
  Serial.println(F("  ZU5 / ZD5 = servo Z em passos de 5 graus"));
  Serial.println(F("  HX / HY / HZ (HZ posiciona o servo)"));
  Serial.println(F("  HOME"));
  Serial.println(F("  SEN"));
}

void loop() {
  if (!Serial.available()) return;

  String cmd = Serial.readStringUntil('\n');
  cmd.trim();
  cmd.toUpperCase();

  if (cmd == "SEN") {
    printSensors();
    Serial.println(F("OK"));
    return;
  }

  if (cmd == "HX") {
    if (homeAxis("X", PIN_STEP_X, PIN_DIR_X, PIN_LIM_X, HOME_DIR_X, SPEED_HOME_XY_FAST, SPEED_HOME_XY_SLOW)) {
      Serial.println(F("OK"));
    } else {
      Serial.println(F("ERRO: HOME X falhou."));
    }
    return;
  }

  if (cmd == "HY") {
    if (homeAxis("Y", PIN_STEP_Y, PIN_DIR_Y, PIN_LIM_Y, HOME_DIR_Y, SPEED_HOME_XY_FAST, SPEED_HOME_XY_SLOW)) {
      Serial.println(F("OK"));
    } else {
      Serial.println(F("ERRO: HOME Y falhou."));
    }
    return;
  }

  if (cmd == "HZ") {
    Serial.println(F("=== HOME Z (servo) ==="));
    moveServoZTo(SERVO_Z_HOME_ANGLE);
    Serial.println(F("OK"));
    return;
  }

  if (cmd == "HOME") {
    Serial.println(F("=== HOME COMPLETO ==="));

    Serial.println(F("=== HOME Z (servo) ==="));
    moveServoZTo(SERVO_Z_HOME_ANGLE);
    if (!homeAxis("X", PIN_STEP_X, PIN_DIR_X, PIN_LIM_X, HOME_DIR_X, SPEED_HOME_XY_FAST, SPEED_HOME_XY_SLOW)) {
      Serial.println(F("ERRO: HOME X falhou."));
      return;
    }
    if (!homeAxis("Y", PIN_STEP_Y, PIN_DIR_Y, PIN_LIM_Y, HOME_DIR_Y, SPEED_HOME_XY_FAST, SPEED_HOME_XY_SLOW)) {
      Serial.println(F("ERRO: HOME Y falhou."));
      return;
    }

    Serial.println(F("=== HOME COMPLETO FINALIZADO ==="));
    Serial.println(F("OK"));
    return;
  }

  if (cmd.length() < 2) return;

  if (cmd.startsWith("XY")) {
    String payload = cmd.substring(2);
    int commaIndex = payload.indexOf(',');

    if (commaIndex < 0) {
      Serial.println(F("ERRO: comando XY invalido. Use XYdx,dy."));
      return;
    }

    float dx = payload.substring(0, commaIndex).toFloat();
    float dy = payload.substring(commaIndex + 1).toFloat();

    Serial.print(F("Movendo XY "));
    Serial.print(dx);
    Serial.print(F(", "));
    Serial.print(dy);
    Serial.println(F("mm"));

    if (moveXYMM(dx, dy)) {
      Serial.println(F("OK"));
    } else {
      Serial.println(F("ERRO: movimento XY interrompido por fim de curso."));
    }
    return;
  }

  String dir = cmd.substring(0, 2);
  float mm = 1.0;

  if (cmd.length() > 2) {
    mm = cmd.substring(2).toFloat();
    if (mm <= 0) mm = 1.0;
  }

  if (dir == "ZU" || dir == "ZD") {
    float requestedDegrees = cmd.length() > 2 ? mm : SERVO_Z_STEP_DEGREES;
    int stepDegrees = max(1, (int)round(requestedDegrees));
    int direction = dir == "ZU" ? SERVO_Z_UP_DIRECTION : -SERVO_Z_UP_DIRECTION;
    int targetAngle = servoZAngle + direction * stepDegrees;

    Serial.print(F("Movendo servo Z: "));
    Serial.print(dir);
    Serial.print(F(" "));
    Serial.print(stepDegrees);
    Serial.println(F(" graus"));

    moveServoZTo(targetAngle);
    Serial.println(F("OK"));
    return;
  }

  Serial.print(F("Movendo "));
  Serial.print(dir);
  Serial.print(F(" "));
  Serial.print(mm);
  Serial.println(F("mm"));

  bool ok = false;

  if      (dir == "XR") ok = moveStepsMM(PIN_STEP_X, PIN_DIR_X, PIN_LIM_X, oppositeDir(HOME_DIR_X), HOME_DIR_X, mm);
  else if (dir == "XL") ok = moveStepsMM(PIN_STEP_X, PIN_DIR_X, PIN_LIM_X, HOME_DIR_X, HOME_DIR_X, mm);
  else if (dir == "YF") ok = moveStepsMM(PIN_STEP_Y, PIN_DIR_Y, PIN_LIM_Y, HOME_DIR_Y, HOME_DIR_Y, mm);
  else if (dir == "YB") ok = moveStepsMM(PIN_STEP_Y, PIN_DIR_Y, PIN_LIM_Y, oppositeDir(HOME_DIR_Y), HOME_DIR_Y, mm);
  else {
    Serial.println(F("Comando desconhecido."));
    return;
  }

  if (ok) {
    Serial.println(F("OK"));
  } else {
    Serial.println(F("ERRO: movimento interrompido por fim de curso."));
  }
}

















