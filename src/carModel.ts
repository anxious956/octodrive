import * as THREE from 'three';
import { CAR_HALF_L, CAR_HALF_W } from './config';

const bodyGeo = new THREE.BoxGeometry(CAR_HALF_W * 2, 0.55, CAR_HALF_L * 2);
const cabinGeo = new THREE.BoxGeometry(1.66, 0.52, 2.3);
const wheelGeo = new THREE.CylinderGeometry(0.34, 0.34, 0.26, 14).rotateZ(Math.PI / 2);
const lampGeo = new THREE.BoxGeometry(0.42, 0.14, 0.06);

const glass = new THREE.MeshLambertMaterial({ color: 0x1c2630 });
const tyre = new THREE.MeshLambertMaterial({ color: 0x17181a });
const headlight = new THREE.MeshBasicMaterial({ color: 0xfff6d8 });
const taillight = new THREE.MeshBasicMaterial({ color: 0xd9281e });
const paints = new Map<number, THREE.MeshLambertMaterial>();

export interface CarMesh extends THREE.Group {
  userData: { frontWheels: THREE.Object3D[] };
}

/** A simple car facing +Z, with its origin on the ground under its centre. */
export function makeCar(color: number): CarMesh {
  let paint = paints.get(color);
  if (!paint) paints.set(color, (paint = new THREE.MeshLambertMaterial({ color })));

  const car = new THREE.Group() as CarMesh;
  const body = new THREE.Mesh(bodyGeo, paint);
  body.position.y = 0.62;
  body.castShadow = true;
  const cabin = new THREE.Mesh(cabinGeo, glass);
  cabin.position.set(0, 1.15, -0.25);
  cabin.castShadow = true;
  car.add(body, cabin);

  car.userData.frontWheels = [];
  for (const sx of [-1, 1]) {
    for (const sz of [-1, 1]) {
      const pivot = new THREE.Group();
      pivot.position.set(sx * CAR_HALF_W, 0.34, sz * 1.45);
      pivot.add(new THREE.Mesh(wheelGeo, tyre));
      car.add(pivot);
      if (sz > 0) car.userData.frontWheels.push(pivot);
    }
    const front = new THREE.Mesh(lampGeo, headlight);
    front.position.set(sx * 0.62, 0.7, CAR_HALF_L + 0.01);
    const rear = new THREE.Mesh(lampGeo, taillight);
    rear.position.set(sx * 0.62, 0.7, -CAR_HALF_L - 0.01);
    car.add(front, rear);
  }
  return car;
}
