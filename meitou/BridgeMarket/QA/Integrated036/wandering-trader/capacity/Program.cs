using System;
using Meitou.Simulation.Items;
using static BridgeMarket.Wandering.OpeningPurseCapacity;
var food=new ItemInstance{Record="qa-food",Width=2,Height=1,StackLimit=5};
var cargo=new Inventory(4,3);
int n=0;
void Need(int want,int got){if(want!=got)throw new Exception($"Case {n+1}: expected {want}, got {got}"); ++n;}
Need(30,FoodUnits(cargo,food));
Need(7,FoodUnits(cargo,food,7));
Need(6,FoodUnits(new Inventory(4,3){Limited=true},food));
Need(1,FoodUnits(new Inventory(2,1){Limited=true},food));
Need(0,FoodUnits(new Inventory(1,1),food));
Need(0,FoodUnits(cargo,food,4097));
cargo.Add(food.WithQuantity(3));
Need(30,FoodUnits(cargo,food));
Need(3,cargo.Items[0].Quantity);
Need(1,food.Quantity);
Console.WriteLine($"PASS: {n} Meitou inventory packing checks");
